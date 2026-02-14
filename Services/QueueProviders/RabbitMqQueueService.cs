using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MailJournalProcessorFunctionApp.Interfaces;
using MailJournalProcessorFunctionApp.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace MailJournalProcessorFunctionApp.Services.QueueProviders
{
    /// <summary>
    /// RabbitMQ implementation of <see cref="IQueueService"/>.
    /// </summary>
    public class RabbitMqQueueService : IQueueService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<RabbitMqQueueService> _logger;
        private readonly ICustomTelemetry _telemetry;

        private readonly string _emailProcessingQueueName;
        private readonly string _blobExportQueueName;

        // ✅ Static to persist across service instances, lazy initialization
        private static IConnection? _connection;
        private static IChannel? _channel;
        private static readonly SemaphoreSlim _connectionLock = new(1, 1);

        public RabbitMqQueueService(
            IConfiguration configuration,
            ILogger<RabbitMqQueueService> logger,
            ICustomTelemetry telemetry)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));

            _emailProcessingQueueName = configuration["Queues:EmailProcessing"] ?? "email-processing-queue";
            _blobExportQueueName = configuration["Queues:BlobExport"] ?? "blob-export-queue";

            // ✅ FIXED: No blocking async in constructor - connection established on first use
        }

        /// <summary>
        /// Ensures RabbitMQ connection and channel are established (lazy initialization).
        /// </summary>
        private async Task EnsureConnectionAsync(CancellationToken cancellationToken)
        {
            await _connectionLock.WaitAsync(cancellationToken);

            try
            {
                // Check if connection is already open
                if (_connection?.IsOpen == true && _channel?.IsOpen == true)
                {
                    _logger.LogDebug("RabbitMQ connection already established.");
                    return;
                }

                _logger.LogInformation("🔌 Establishing RabbitMQ connection...");

                var factory = new ConnectionFactory
                {
                    HostName = _configuration["RabbitMq:HostName"] ?? "localhost",
                    Port = int.Parse(_configuration["RabbitMq:Port"] ?? "5672"),
                    UserName = _configuration["RabbitMq:UserName"] ?? "guest",
                    Password = _configuration["RabbitMq:Password"] ?? "guest",
                    AutomaticRecoveryEnabled = true,
                    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
                };

                // ✅ FIXED: Proper async API usage
                _connection = await factory.CreateConnectionAsync(cancellationToken);
                _channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);

                // Declare queues (idempotent)
                await _channel.QueueDeclareAsync(
                    queue: _emailProcessingQueueName,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: cancellationToken);

                await _channel.QueueDeclareAsync(
                    queue: _blobExportQueueName,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: cancellationToken);

                _logger.LogInformation("✅ RabbitMQ connection established. Queues: {EmailQueue}, {BlobQueue}",
                    _emailProcessingQueueName, _blobExportQueueName);

                _telemetry.TrackEvent("RabbitMQ_Connection_Initialized", new Dictionary<string, string>
                {
                    { "HostName", factory.HostName },
                    { "Port", factory.Port.ToString() },
                    { "EmailProcessingQueue", _emailProcessingQueueName },
                    { "BlobExportQueue", _blobExportQueueName }
                });
            }
            finally
            {
                _connectionLock.Release();
            }
        }

        /// <inheritdoc/>
        public async Task EnqueueBlobExportAsync(string journaledUser, string emailId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(journaledUser))
                throw new ArgumentException("Journaled user cannot be null or empty.", nameof(journaledUser));

            if (string.IsNullOrWhiteSpace(emailId))
                throw new ArgumentException("Email ID cannot be null or empty.", nameof(emailId));

            // ✅ Ensure connection is established before publishing
            await EnsureConnectionAsync(cancellationToken);

            _logger.LogInformation("📤 Enqueuing blob export to RabbitMQ for EmailId={EmailId}", emailId);

            try
            {
                var payload = new QueueExportToBlobDto
                {
                    UserId = journaledUser,
                    MessageId = emailId
                };

                var messageJson = JsonSerializer.Serialize(payload);
                var body = Encoding.UTF8.GetBytes(messageJson);

                await _channel.BasicPublishAsync(
                    exchange: string.Empty,
                    routingKey: _blobExportQueueName,
                    body: body,
                    mandatory: false,
                    cancellationToken: cancellationToken);

                _logger.LogInformation("✅ Successfully enqueued blob export to RabbitMQ for EmailId={EmailId}", emailId);

                _telemetry.TrackEvent("RabbitMQ.BlobExport_Enqueued", new Dictionary<string, string>
                {
                    { "EmailId", emailId },
                    { "JournaledUser", journaledUser },
                    { "QueueName", _blobExportQueueName }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Failed to enqueue blob export to RabbitMQ for EmailId={EmailId}", emailId);
                _telemetry.TrackException(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task EnqueueEmailProcessingAsync(string notificationId, string userId, string messageId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(notificationId))
                throw new ArgumentException("Notification ID cannot be null or empty.", nameof(notificationId));

            if (string.IsNullOrWhiteSpace(userId))
                throw new ArgumentException("User ID cannot be null or empty.", nameof(userId));

            if (string.IsNullOrWhiteSpace(messageId))
                throw new ArgumentException("Message ID cannot be null or empty.", nameof(messageId));

            // ✅ Ensure connection is established before publishing
            await EnsureConnectionAsync(cancellationToken);

            _logger.LogInformation("📤 Enqueuing email processing to RabbitMQ for MessageId={MessageId}", messageId);

            try
            {
                var payload = new EmailFetchRequest
                {
                    NotificationId = notificationId,
                    UserId = userId,
                    MessageId = messageId
                };

                var messageJson = JsonSerializer.Serialize(payload);
                var body = Encoding.UTF8.GetBytes(messageJson);

                await _channel.BasicPublishAsync(
                    exchange: string.Empty,
                    routingKey: _emailProcessingQueueName,
                    body: body,
                    mandatory: false,
                    cancellationToken: cancellationToken);

                _logger.LogInformation("✅ Successfully enqueued email processing to RabbitMQ for MessageId={MessageId}", messageId);

                _telemetry.TrackEvent("RabbitMQ.EmailProcessing_Enqueued", new Dictionary<string, string>
                {
                    { "NotificationId", notificationId },
                    { "UserId", userId },
                    { "MessageId", messageId },
                    { "QueueName", _emailProcessingQueueName }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Failed to enqueue email processing to RabbitMQ for MessageId={MessageId}", messageId);
                _telemetry.TrackException(ex);
                throw;
            }
        }
    }
}