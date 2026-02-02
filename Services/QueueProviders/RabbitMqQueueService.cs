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
        private readonly IConnection _connection;
        private readonly IChannel _channel;

        private readonly string _emailProcessingQueueName;
        private readonly string _blobExportQueueName;

        public RabbitMqQueueService(
            IConfiguration configuration,
            ILogger<RabbitMqQueueService> logger,
            ICustomTelemetry telemetry)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));

            var factory = new ConnectionFactory
            {
                HostName = configuration["RabbitMq:Host"] ?? "localhost",
                Port = int.Parse(configuration["RabbitMq:Port"] ?? "5672"),
                UserName = configuration["RabbitMq:Username"] ?? "guest",
                Password = configuration["RabbitMq:Password"] ?? "guest"
            };

            _connection = factory.CreateConnectionAsync().GetAwaiter().GetResult();
            _channel = _connection.CreateChannelAsync().GetAwaiter().GetResult();

            _emailProcessingQueueName = configuration["Queues:EmailProcessing"] ?? "email-processing-queue";
            _blobExportQueueName = configuration["Queues:BlobExport"] ?? "blob-export-queue";

            // Declare queues  
            _channel.QueueDeclareAsync(
                queue: _emailProcessingQueueName,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null).GetAwaiter().GetResult();

            _channel.QueueDeclareAsync(
                queue: _blobExportQueueName,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null).GetAwaiter().GetResult();
        }

        /// <inheritdoc/>  
        public async Task EnqueueBlobExportAsync(string journaledUser, string emailId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(journaledUser))
                throw new ArgumentException("Journaled user cannot be null or empty.", nameof(journaledUser));

            if (string.IsNullOrWhiteSpace(emailId))
                throw new ArgumentException("Email ID cannot be null or empty.", nameof(emailId));

            _logger.LogInformation("📤 Enqueuing blob export to RabbitMQ for EmailId={EmailId}", emailId);

            try
            {
                var payload = new QueueExportToBlobDto
                {
                    Id = emailId,
                    JournaledUser = journaledUser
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