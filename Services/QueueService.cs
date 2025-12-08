using Azure.Storage.Queues;
using MailJournalProcessorFunctionApp.Interfaces;
using MailJournalProcessorFunctionApp.Models;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;

namespace MailJournalProcessorFunctionApp.Services
{
    /// <summary>  
    /// Provides Azure Storage Queue operations for email processing and blob export workflows.  
    /// </summary>  
    /// <remarks>  
    /// Uses Azure.Storage.Queues SDK for queue operations.  
    /// Tracks telemetry for all enqueue operations.  
    /// </remarks>  
    public class QueueService : IQueueService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<QueueService> _logger;
        private readonly ICustomTelemetry _telemetry;

        // Queue names  
        private const string EmailProcessingQueueName = "email-processing-queue";
        private const string BlobExportQueueName = "blob-export-queue";

        public QueueService(
            IConfiguration configuration,
            ILogger<QueueService> logger,
            ICustomTelemetry telemetry)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));
        }

        /// <inheritdoc/>  
        public async Task EnqueueBlobExportAsync(string journaledUser, string emailId)
        {
            if (string.IsNullOrWhiteSpace(journaledUser))
                throw new ArgumentException("Journaled user cannot be null or empty.", nameof(journaledUser));

            if (string.IsNullOrWhiteSpace(emailId))
                throw new ArgumentException("Email ID cannot be null or empty.", nameof(emailId));

            _logger.LogInformation("📤 Enqueuing blob export for User={User}, EmailId={EmailId}", journaledUser, emailId);

            try
            {
                var queueClient = GetQueueClient(BlobExportQueueName);

                var payload = new QueueExportToBlobDto
                {
                    Id = emailId,
                    JournaledUser = journaledUser
                };

                var messageJson = JsonSerializer.Serialize(payload);

                await queueClient.SendMessageAsync(messageJson);

                _logger.LogInformation("✅ Successfully enqueued blob export for EmailId={EmailId}", emailId);

                _telemetry.TrackEvent("BlobExport_Enqueued", new Dictionary<string, string>
                {
                    { "EmailId", emailId },
                    { "JournaledUser", journaledUser },
                    { "QueueName", BlobExportQueueName }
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
        public async Task EnqueueEmailProcessingAsync(string notificationId, string userId, string messageId)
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
                var queueClient = GetQueueClient(EmailProcessingQueueName);

                var payload = new EmailFetchRequest
                {
                    NotificationId = notificationId,
                    UserId = userId,
                    MessageId = messageId
                };

                var messageJson = JsonSerializer.Serialize(payload);

                await queueClient.SendMessageAsync(messageJson);

                _logger.LogInformation("✅ Successfully enqueued email processing for MessageId={MessageId}", messageId);

                _telemetry.TrackEvent("EmailProcessing_Enqueued", new Dictionary<string, string>
                {
                    { "NotificationId", notificationId },
                    { "UserId", userId },
                    { "MessageId", messageId },
                    { "QueueName", EmailProcessingQueueName }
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

        /// <summary>  
        /// Creates a QueueClient for the specified queue name.  
        /// </summary>  
        /// <param name="queueName">The name of the Azure Storage Queue.</param>  
        /// <returns>A configured <see cref="QueueClient"/> instance.</returns>  
        /// <exception cref="InvalidOperationException">Thrown if connection string is missing.</exception>  
        private QueueClient GetQueueClient(string queueName)
        {
            var connectionString = _configuration["AzureWebJobsStorage"]
                                   ?? _configuration.GetConnectionString("AzureWebJobsStorage");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                _logger.LogError("❌ AzureWebJobsStorage connection string is not configured.");
                throw new InvalidOperationException("AzureWebJobsStorage connection string is not configured.");
            }

            var queueClient = new QueueClient(connectionString, queueName, new QueueClientOptions
            {
                MessageEncoding = QueueMessageEncoding.Base64 // ✅ Ensures compatibility  
            });

            // ✅ Create queue if it doesn't exist (idempotent)  
            queueClient.CreateIfNotExists();

            _logger.LogDebug("📡 Created/Retrieved queue client for: {QueueName}", queueName);

            return queueClient;
        }
    }
}