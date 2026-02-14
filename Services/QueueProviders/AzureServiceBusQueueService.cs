using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Azure.Messaging.ServiceBus;
using MailJournalProcessorFunctionApp.Interfaces;
using MailJournalProcessorFunctionApp.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MailJournalProcessorFunctionApp.Services.QueueProviders
{
    /// <summary>  
    /// Azure Service Bus implementation of <see cref="IQueueService"/>.  
    /// </summary>  
    public class AzureServiceBusQueueService : IQueueService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<AzureServiceBusQueueService> _logger;
        private readonly ICustomTelemetry _telemetry;
        private readonly ServiceBusClient _client;

        private readonly string _emailProcessingQueueName;
        private readonly string _blobExportQueueName;

        public AzureServiceBusQueueService(
            IConfiguration configuration,
            ILogger<AzureServiceBusQueueService> logger,
            ICustomTelemetry telemetry)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));

            var connectionString = configuration["AzureServiceBus:ConnectionString"];
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("Azure Service Bus connection string is not configured.");
            }

            _client = new ServiceBusClient(connectionString);

            _emailProcessingQueueName = configuration["Queues:EmailProcessing"] ?? "email-processing-queue";
            _blobExportQueueName = configuration["Queues:BlobExport"] ?? "blob-export-queue";
        }

        /// <inheritdoc/>  
        public async Task EnqueueBlobExportAsync(string journaledUser, string emailId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(journaledUser))
                throw new ArgumentException("Journaled user cannot be null or empty.", nameof(journaledUser));

            if (string.IsNullOrWhiteSpace(emailId))
                throw new ArgumentException("Email ID cannot be null or empty.", nameof(emailId));

            _logger.LogInformation("📤 Enqueuing blob export to Service Bus for EmailId={EmailId}", emailId);

            try
            {
                var sender = _client.CreateSender(_blobExportQueueName);

                var payload = new QueueExportToBlobDto
                {
                    UserId = journaledUser,
                    MessageId = emailId
                };

                var messageJson = JsonSerializer.Serialize(payload);
                var message = new ServiceBusMessage(messageJson)
                {
                    ContentType = "application/json",
                    MessageId = Guid.NewGuid().ToString()
                };

                await sender.SendMessageAsync(message, cancellationToken);

                _logger.LogInformation("✅ Successfully enqueued blob export to Service Bus for EmailId={EmailId}", emailId);

                _telemetry.TrackEvent("AzureServiceBus.BlobExport_Enqueued", new Dictionary<string, string>
                {
                    { "EmailId", emailId },
                    { "JournaledUser", journaledUser },
                    { "QueueName", _blobExportQueueName }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Failed to enqueue blob export to Service Bus for EmailId={EmailId}", emailId);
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

            _logger.LogInformation("📤 Enqueuing email processing to Service Bus for MessageId={MessageId}", messageId);

            try
            {
                var sender = _client.CreateSender(_emailProcessingQueueName);

                var payload = new EmailFetchRequest
                {
                    NotificationId = notificationId,
                    UserId = userId,
                    MessageId = messageId
                };

                var messageJson = JsonSerializer.Serialize(payload);
                var message = new ServiceBusMessage(messageJson)
                {
                    ContentType = "application/json",
                    MessageId = Guid.NewGuid().ToString()
                };

                await sender.SendMessageAsync(message, cancellationToken);

                _logger.LogInformation("✅ Successfully enqueued email processing to Service Bus for MessageId={MessageId}", messageId);

                _telemetry.TrackEvent("AzureServiceBus.EmailProcessing_Enqueued", new Dictionary<string, string>
                {
                    { "NotificationId", notificationId },
                    { "UserId", userId },
                    { "MessageId", messageId },
                    { "QueueName", _emailProcessingQueueName }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Failed to enqueue email processing to Service Bus for MessageId={MessageId}", messageId);
                _telemetry.TrackException(ex);
                throw;
            }
        }
    }
}