using MailJournalProcessorFunctionApp.Infrastructure;  
using MailJournalProcessorFunctionApp.Interfaces;  
using MailJournalProcessorFunctionApp.Models;  
using MailJournalProcessorFunctionApp.Services;  
using Microsoft.Azure.Functions.Worker;  
using Microsoft.Extensions.Logging;  
using System;  
using System.Collections.Generic;  
using System.Text.Json;  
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
  
        public FetchAndInsertEmailFunction(  
            IGraphEmailService graphEmailService,  
            IEmailRepository emailRepository,  
            IQueueService queueService,  
            ILogger<FetchAndInsertEmailFunction> logger,  
            ICustomTelemetry telemetry)  
            : base(logger, telemetry)  
        {  
            _graphEmailService = graphEmailService;  
            _emailRepository = emailRepository;  
            _queueService = queueService;  
        }  
  
        [Function("FetchAndInsertEmail")]  
        // ❌ REMOVED: OpenApiOperation, OpenApiSecurity (not compatible with Isolated Worker)  
        public async Task Run(  
            [QueueTrigger("email-processing-queue", Connection = "AzureWebJobsStorage")] string queueMessage)  
        {  
            LogStart(nameof(FetchAndInsertEmailFunction), new { queueMessage });  
  
            EmailFetchRequest request;  
            try  
            {  
                request = JsonSerializer.Deserialize<EmailFetchRequest>(queueMessage)!;  
            }  
            catch (Exception ex)  
            {  
                _logger.LogError(ex, "Failed to deserialize queue message.");  
                _telemetry.TrackException(ex);  
                return;  
            }  
  
            if (string.IsNullOrEmpty(request.UserId) || string.IsNullOrEmpty(request.MessageId))  
            {  
                _logger.LogWarning("Invalid queue message: {Message}", queueMessage);  
                _telemetry.TrackEvent("InvalidQueuePayload");  
                return;  
            }  
  
            try  
            {  
                if (await _emailRepository.ExistsAsync(request.MessageId))  
                {  
                    _logger.LogInformation("Email already exists: {MessageId}", request.MessageId);  
                    _telemetry.TrackEvent("EmailSkipped_Duplicate");  
                    return;  
                }  
  
                var email = await _graphEmailService.GetEmailAsync(request.UserId, request.MessageId);  
                email.BlobStorageUrl = "PendingExport";  
  
                await _emailRepository.InsertAsync(email);  
                await _queueService.EnqueueBlobExportAsync(email.JournaledUser, email.Id);  
  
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
            }  
  
            LogEnd(nameof(FetchAndInsertEmailFunction));  
        }  
    }  
}  