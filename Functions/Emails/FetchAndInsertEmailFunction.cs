using MailJournalProcessorFunctionApp.Infrastructure;
using MailJournalProcessorFunctionApp.Interfaces;
using MailJournalProcessorFunctionApp.Models;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Azure.Storage.Queues;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MailJournalProcessorFunctionApp.Functions.Emails
{
    /// <summary>  
    /// Processes queued requests to fetch, persist, and enqueue emails for blob export.  
    /// </summary>  
    public class FetchAndInsertEmailFunction : BaseFunction
    {
        private readonly IGraphEmailService _graphEmailService;
        private readonly IEmailRepository _emailRepository;
        private readonly IQueueService _queueService;
        private readonly AppConfig _config;

        public FetchAndInsertEmailFunction(
            IGraphEmailService graphEmailService,
            IEmailRepository emailRepository,
            IQueueService queueService,
            IOptions<AppConfig> config,
            ILogger<FetchAndInsertEmailFunction> logger,
            ICustomTelemetry telemetry)
            : base(logger, telemetry)
        {
            _graphEmailService = graphEmailService;
            _emailRepository = emailRepository;
            _queueService = queueService;
            _config = config.Value;
        }

        [Function("FetchAndInsertEmail")]
        public async Task Run(
            [QueueTrigger("email-processing-queue", Connection = "AzureWebJobsStorage")] string queueMessage,
            CancellationToken cancellationToken)
        {
            LogStart(nameof(FetchAndInsertEmailFunction), new { queueMessage });

            EmailFetchRequest? request;
            try
            {
                request = JsonSerializer.Deserialize<EmailFetchRequest>(queueMessage);
                if (request == null)
                {
                    _logger.LogError("Deserialized request is null for message: {Message}", queueMessage);
                    _telemetry.TrackEvent("InvalidQueueMessage_Null", new Dictionary<string, string>
                    {
                        { "QueueMessage", queueMessage }
                    });
                    await MoveToDeadLetterQueueAsync(queueMessage);
                    return;
                }
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize queue message: {Message}", queueMessage);
                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "QueueMessage", queueMessage }
                });
                await MoveToDeadLetterQueueAsync(queueMessage);
                return;
            }

            if (string.IsNullOrWhiteSpace(request.UserId) || string.IsNullOrWhiteSpace(request.MessageId))
            {
                _logger.LogWarning("Invalid queue message: UserId or MessageId is missing. Message: {Message}", queueMessage);
                _telemetry.TrackEvent("InvalidQueueMessage_MissingFields", new Dictionary<string, string>
                {
                    { "UserId", request.UserId ?? "null" },
                    { "MessageId", request.MessageId ?? "null" }
                });
                await MoveToDeadLetterQueueAsync(queueMessage);
                return;
            }

            try
            {
                if (await _emailRepository.ExistsAsync(request.MessageId, cancellationToken))
                {
                    _logger.LogInformation("Email already exists: {MessageId}", request.MessageId);
                    _telemetry.TrackEvent("EmailSkipped_Duplicate");
                    return;
                }

                var email = await _graphEmailService.GetEmailAsync(request.UserId, request.MessageId, cancellationToken);
                email.BlobStorageUrl = "PendingExport";

                await _emailRepository.InsertAsync(email, cancellationToken);
                await _queueService.EnqueueBlobExportAsync(email.JournaledUser, email.Id, cancellationToken);

                _telemetry.TrackEvent("EmailProcessed", new Dictionary<string, string>
                {
                    { "UserId", request.UserId },
                    { "MessageId", request.MessageId }
                });

                _logger.LogInformation("✅ Email processed and queued for export.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing email for User={UserId}, Message={MessageId}",
                    request.UserId, request.MessageId);
                _telemetry.TrackException(ex);
                throw; // Let Azure Functions handle retry logic  
            }

            LogEnd(nameof(FetchAndInsertEmailFunction));
        }

        private async Task MoveToDeadLetterQueueAsync(string queueMessage)
        {
            try
            {
                // Use dead-letter queue naming convention  
                var deadLetterQueueName = $"{_config.AzureStorageQueueName}-poison";
                var connectionString = _config.AzureStorageQueueConnectionString;

                var queueClient = new QueueClient(connectionString, deadLetterQueueName);
                await queueClient.CreateIfNotExistsAsync();
                await queueClient.SendMessageAsync(queueMessage);

                _logger.LogWarning("Moved invalid message to dead-letter queue: {QueueName}", deadLetterQueueName);
                _telemetry.TrackEvent("Message_MovedToDeadLetter", new Dictionary<string, string>
                {
                    { "QueueName", deadLetterQueueName }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to move message to dead-letter queue");
                _telemetry.TrackException(ex);
            }
        }
    }
}