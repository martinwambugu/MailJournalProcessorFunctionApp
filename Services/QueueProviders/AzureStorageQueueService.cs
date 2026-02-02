using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Azure.Storage.Queues;
using MailJournalProcessorFunctionApp.Interfaces;
using MailJournalProcessorFunctionApp.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MailJournalProcessorFunctionApp.Services.QueueProviders
{
    /// <summary>  
    /// Azure Storage Queue implementation of <see cref="IQueueService"/>.  
    /// </summary>  
    public class AzureStorageQueueService : IQueueService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<AzureStorageQueueService> _logger;
        private readonly ICustomTelemetry _telemetry;

        private readonly string _emailProcessingQueueName;
        private readonly string _blobExportQueueName;

        public AzureStorageQueueService(
            IConfiguration configuration,
            ILogger<AzureStorageQueueService> logger,
            ICustomTelemetry telemetry)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));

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

            _logger.LogInformation("📤 Enqueuing blob export for User={User}, EmailId={EmailId}", journaledUser, emailId);

            try
            {
                var queueClient = GetQueueClient(_blobExportQueueName);

                var payload = new QueueExportToBlobDto
                {
                    Id = emailId,
                    JournaledUser = journaledUser
                };

                var messageJson = JsonSerializer.Serialize(payload);
                await queueClient.SendMessageAsync(messageJson, cancellationToken);

                _logger.LogInformation("✅ Successfully enqueued blob export for EmailId={EmailId}", emailId);

                _telemetry.TrackEvent("AzureStorageQueue.BlobExport_Enqueued", new Dictionary<string, string>
                {
                    { "EmailId", emailId },
                    { "JournaledUser", journaledUser },
                    { "QueueName", _blobExportQueueName }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Failed to enqueue blob export for EmailId={EmailId}", emailId);
                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "EmailId", emailId },
                    { "JournaledUser", journaledUser }
                });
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

            _logger.LogInformation("📤 Enqueuing email processing for User={UserId}, Message={MessageId}", userId, messageId);

            try
            {
                var queueClient = GetQueueClient(_emailProcessingQueueName);

                var payload = new EmailFetchRequest
                {
                    NotificationId = notificationId,
                    UserId = userId,
                    MessageId = messageId
                };

                var messageJson = JsonSerializer.Serialize(payload);
                await queueClient.SendMessageAsync(messageJson, cancellationToken);

                _logger.LogInformation("✅ Successfully enqueued email processing for MessageId={MessageId}", messageId);

                _telemetry.TrackEvent("AzureStorageQueue.EmailProcessing_Enqueued", new Dictionary<string, string>
                {
                    { "NotificationId", notificationId },
                    { "UserId", userId },
                    { "MessageId", messageId },
                    { "QueueName", _emailProcessingQueueName }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Failed to enqueue email processing for MessageId={MessageId}", messageId);
                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "NotificationId", notificationId },
                    { "UserId", userId },
                    { "MessageId", messageId }
                });
                throw;
            }
        }

        private QueueClient GetQueueClient(string queueName)
        {
            var connectionString = _configuration["AzureWebJobsStorage"]
                                   ?? _configuration.GetConnectionString("AzureWebJobsStorage");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                _logger.LogCritical("AzureWebJobsStorage connection string is missing");
                throw new InvalidOperationException("AzureWebJobsStorage connection string is not configured.");
            }

            var queueClient = new QueueClient(connectionString, queueName, new QueueClientOptions
            {
                MessageEncoding = QueueMessageEncoding.Base64
            });

            queueClient.CreateIfNotExists();

            _logger.LogDebug("📡 Created/Retrieved Azure Storage Queue client for: {QueueName}", queueName);
            return queueClient;
        }
    }
}