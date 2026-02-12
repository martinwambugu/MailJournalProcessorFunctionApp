using MailJournalProcessorFunctionApp.Infrastructure;
using MailJournalProcessorFunctionApp.Interfaces;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.WebJobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MailJournalProcessorFunctionApp.Functions.Emails
{
    /// <summary>  
    /// Consumes email notification messages from RabbitMQ and processes them.  
    /// </summary>  
    /// <remarks>  
    /// <para>  
    /// This function connects to RabbitMQ, consumes messages from the configured queue,  
    /// fetches email details from Microsoft Graph, and stores them in PostgreSQL.  
    /// </para>  
    /// <para>  
    /// <b>Key Features:</b>  
    /// - Auto-reconnection on connection failure  
    /// - Message acknowledgment after successful processing  
    /// - Negative acknowledgment (nack) with requeue on transient failures  
    /// - Dead-letter queue routing for permanent failures  
    /// </para>  
    /// <para>  
    /// <b>Trigger:</b> Timer-triggered every 30 seconds to maintain connection health.  
    /// </para>  
    /// </remarks>  
    public class EmailProcessorFunction : BaseFunction
    {
        private readonly IGraphEmailService _graphEmailService;
        private readonly IEmailRepository _emailRepository;
        private readonly IQueueService _queueService;
        private readonly IErrorClassifier _errorClassifier;
        private readonly IConfiguration _config;

        // ✅ Static to persist across function invocations
        private static IConnection? _connection;
        private static IChannel? _channel;
        private static readonly SemaphoreSlim _connectionLock = new(1, 1);

        public EmailProcessorFunction(
            IGraphEmailService graphEmailService,
            IEmailRepository emailRepository,
            IQueueService queueService,
            IErrorClassifier errorClassifier,
            IConfiguration config,
            ILogger<EmailProcessorFunction> logger,
            ICustomTelemetry telemetry)
            : base(logger, telemetry)
        {
            _graphEmailService = graphEmailService ?? throw new ArgumentNullException(nameof(graphEmailService));
            _emailRepository = emailRepository ?? throw new ArgumentNullException(nameof(emailRepository));
            _queueService = queueService ?? throw new ArgumentNullException(nameof(queueService));
            _errorClassifier = errorClassifier ?? throw new ArgumentNullException(nameof(errorClassifier));
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        /// <summary>  
        /// Timer-triggered function that maintains RabbitMQ connection and processes messages.  
        /// </summary>  
        /// <remarks>  
        /// <para>  
        /// <b>Schedule:</b> Runs every 30 seconds using CRON expression "*/30 * * * * *"  
        /// </para>  
        /// <para>  
        /// This ensures the RabbitMQ connection remains active and messages are continuously processed.  
        /// </para>  
        /// </remarks>  
        [Function("EmailProcessor")]
        public async Task Run(
            [TimerTrigger("*/30 * * * * *")] TimerInfo timer, // ✅ FIXED: Correct attribute  
            CancellationToken cancellationToken)
        {
            // ✅ Skip if not using RabbitMQ  
            var queueProviderType = _config["QueueProviderType"]?.ToLowerInvariant();
            if (queueProviderType != "rabbitmq")
            {
                _logger.LogDebug("⏭️ Skipping EmailProcessorFunction (QueueProviderType is not RabbitMQ)");
                return;
            }

            LogStart(nameof(EmailProcessorFunction));

            try
            {
                await EnsureRabbitMqConnectionAsync(cancellationToken);
                _logger.LogInformation("✅ RabbitMQ consumer is active and processing messages.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error in EmailProcessorFunction");
                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "Operation", "EmailProcessorFunction" }
                });
            }

            LogEnd(nameof(EmailProcessorFunction));
        }

        /// <summary>  
        /// Ensures RabbitMQ connection is established and message consumer is active.  
        /// </summary>  
        private async Task EnsureRabbitMqConnectionAsync(CancellationToken cancellationToken)
        {
            await _connectionLock.WaitAsync(cancellationToken);

            try
            {
                if (_connection?.IsOpen == true && _channel?.IsOpen == true)
                {
                    _logger.LogDebug("RabbitMQ connection is already active.");
                    return;
                }

                _logger.LogInformation("🔌 Establishing RabbitMQ connection...");

                var factory = new ConnectionFactory
                {
                    HostName = _config["RabbitMq:HostName"] ?? "localhost",
                    Port = int.Parse(_config["RabbitMq:Port"] ?? "5672"),
                    UserName = _config["RabbitMq:UserName"] ?? "guest",
                    Password = _config["RabbitMq:Password"] ?? "guest",
                    VirtualHost = _config["RabbitMq:VirtualHost"] ?? "/",
                    AutomaticRecoveryEnabled = true,
                    NetworkRecoveryInterval = TimeSpan.FromSeconds(10),
                    RequestedHeartbeat = TimeSpan.FromSeconds(60),
                    ///DispatchConsumersAsync = true // ✅ Enable async consumers  
                };

                // ✅ FIXED: Correct async API  
                _connection = await factory.CreateConnectionAsync(cancellationToken);

                // ✅ FIXED: Use CreateChannelAsync() without parameters  
                _channel = await _connection.CreateChannelAsync();

                var queueName = _config["RabbitMq:QueueName"] ?? "email-notifications";

                // Passive declare: only assert queue exists (queue is created elsewhere with x-message-ttl=86400000).
                // Avoids PRECONDITION_FAILED when declaration args would differ from the existing queue.
                await _channel.QueueDeclarePassiveAsync(queueName, cancellationToken);

                // Set prefetch count to 1 for fair dispatch  
                await _channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

                _logger.LogInformation("✅ RabbitMQ connection established. Queue: {QueueName}", queueName);

                // Start consuming messages  
                var consumer = new AsyncEventingBasicConsumer(_channel);
                consumer.ReceivedAsync += async (model, ea) =>
                {
                    await ProcessMessageAsync(ea, cancellationToken);
                };

                await _channel.BasicConsumeAsync(
                    queue: queueName,
                    autoAck: false, // Manual acknowledgment  
                    consumer: consumer);

                _logger.LogInformation("✅ Started consuming messages from RabbitMQ queue: {QueueName}", queueName);

                _telemetry.TrackEvent("RabbitMQ_ConnectionEstablished", new Dictionary<string, string>
                {
                    { "QueueName", queueName },
                    { "HostName", factory.HostName },
                    { "Port", factory.Port.ToString() }
                });
            }
            finally
            {
                _connectionLock.Release();
            }
        }

        /// <summary>  
        /// Processes a single RabbitMQ message.  
        /// </summary>  
        private async Task ProcessMessageAsync(BasicDeliverEventArgs ea, CancellationToken cancellationToken)
        {
            var messageId = ea.BasicProperties?.MessageId ?? Guid.NewGuid().ToString();
            var body = ea.Body.ToArray();
            var messageJson = Encoding.UTF8.GetString(body);

            _logger.LogInformation("📨 Processing message: {MessageId}", messageId);

            try
            {
                // Publisher (MailNotificationFunctionApp) serializes with CamelCase; deserialize case-insensitively.
                var request = JsonSerializer.Deserialize<NotificationQueueMessage>(messageJson, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (request == null || string.IsNullOrWhiteSpace(request.UserId) || string.IsNullOrWhiteSpace(request.MessageId))
                {
                    _logger.LogWarning("⚠️ Invalid message format. MessageId: {MessageId}", messageId);
                    _telemetry.TrackEvent("InvalidMessage_Format", new Dictionary<string, string>
                    {
                        { "MessageId", messageId },
                        { "Payload", messageJson }
                    });

                    // Reject without requeue (send to dead-letter queue)  
                    await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                    return;
                }

                // Note: ExistsAsync check removed - InsertAsync is now idempotent with ON CONFLICT
                // Fetch email from Microsoft Graph  
                var email = await _graphEmailService.GetEmailAsync(request.UserId, request.MessageId, cancellationToken);

                // Set initial blob URL  
                email.BlobStorageUrl = "PendingExport";

                // Insert into PostgreSQL  
                await _emailRepository.InsertAsync(email, cancellationToken);

                _logger.LogInformation("✅ Email inserted into database: {EmailId}", email.Id);

                // Enqueue for blob export  
                await _queueService.EnqueueBlobExportAsync(email.JournaledUser, email.Id, cancellationToken);

                _logger.LogInformation("✅ Email queued for blob export: {EmailId}", email.Id);

                // Acknowledge message  
                await _channel!.BasicAckAsync(ea.DeliveryTag, multiple: false);

                _telemetry.TrackEvent("EmailProcessed_Success", new Dictionary<string, string>
                {
                    { "MessageId", request.MessageId },
                    { "UserId", request.UserId },
                    { "EmailId", email.Id }
                });
            }
            catch (MailJournalProcessorFunctionApp.Exceptions.TransientException ex)
            {
                _logger.LogWarning(ex, "⚠️ Transient error processing RabbitMQ message (will requeue). MessageId={MessageId}, ErrorCode={ErrorCode}",
                    messageId, ex.ErrorCode);

                _telemetry.TrackEvent("RabbitMQ_Processing_Transient_Error", new Dictionary<string, string>
                {
                    { "MessageId", messageId },
                    { "ErrorCode", ex.ErrorCode },
                    { "StatusCode", ex.StatusCode?.ToString() ?? "N/A" }
                });

                // Nack with requeue (transient failure - can be retried)
                await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
            }
            catch (MailJournalProcessorFunctionApp.Exceptions.PermanentException ex)
            {
                _logger.LogError(ex, "❌ Permanent error processing RabbitMQ message (sending to dead-letter). MessageId={MessageId}, ErrorCode={ErrorCode}",
                    messageId, ex.ErrorCode);

                _telemetry.TrackEvent("RabbitMQ_Processing_Permanent_Error", new Dictionary<string, string>
                {
                    { "MessageId", messageId },
                    { "ErrorCode", ex.ErrorCode },
                    { "StatusCode", ex.StatusCode?.ToString() ?? "N/A" }
                });

                // Nack without requeue (permanent failure - send to dead-letter)
                await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
            }
            catch (Exception ex)
            {
                // Unclassified exception - classify it now
                _logger.LogError(ex, "❌ Unclassified error processing RabbitMQ message. MessageId={MessageId}",
                    messageId);

                var classified = _errorClassifier.Classify(ex, $"Process RabbitMQ message {messageId}");

                if (classified is MailJournalProcessorFunctionApp.Exceptions.TransientException)
                {
                    _telemetry.TrackEvent("RabbitMQ_Processing_Transient_Error_Classified", new Dictionary<string, string>
                    {
                        { "MessageId", messageId },
                        { "OriginalException", ex.GetType().Name }
                    });
                    // Nack with requeue (can be retried)
                    await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
                }
                else
                {
                    _telemetry.TrackEvent("RabbitMQ_Processing_Permanent_Error_Classified", new Dictionary<string, string>
                    {
                        { "MessageId", messageId },
                        { "OriginalException", ex.GetType().Name }
                    });
                    // Nack without requeue (send to dead-letter)
                    await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                }
            }
        }
    }

    /// <summary>  
    /// Message payload from RabbitMQ (matches MailNotificationFunctionApp output).  
    /// </summary>  
    public class NotificationQueueMessage
    {
        /// <summary>Unique notification ID from Microsoft Graph webhook.</summary>  
        public string NotificationId { get; set; } = string.Empty;

        /// <summary>Azure AD User ID.</summary>  
        public string UserId { get; set; } = string.Empty;

        /// <summary>Microsoft Graph message ID.</summary>  
        public string MessageId { get; set; } = string.Empty;

        /// <summary>Timestamp when message was queued.</summary>  
        public DateTime QueuedAt { get; set; }

        /// <summary>Change type (created, updated, deleted).</summary>  
        public string ChangeType { get; set; } = string.Empty;

        /// <summary>Subscription ID that triggered the notification.</summary>  
        public string SubscriptionId { get; set; } = string.Empty;
    }
}