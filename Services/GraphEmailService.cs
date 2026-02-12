using Azure.Identity;
using MailJournalProcessorFunctionApp.Interfaces;
using MailJournalProcessorFunctionApp.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MailJournalProcessorFunctionApp.Services
{
    /// <summary>
    /// Retrieves email data from Microsoft Graph and maps it to <see cref="JournaledEmail"/>.
    /// </summary>
    public class GraphEmailService : IGraphEmailService
    {
        private readonly ILogger<GraphEmailService> _logger;
        private readonly ICustomTelemetry _telemetry;
        private readonly IErrorClassifier _errorClassifier;
        private readonly GraphServiceClient _graphClient;

        public GraphEmailService(
            HttpClient httpClient,
            IConfiguration configuration,
            ILogger<GraphEmailService> logger,
            ICustomTelemetry telemetry,
            IErrorClassifier errorClassifier)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));
            _errorClassifier = errorClassifier ?? throw new ArgumentNullException(nameof(errorClassifier));

            var tenantId = configuration["AzureAd:TenantId"] ?? throw new InvalidOperationException("TenantId not configured");
            var clientId = configuration["AzureAd:ClientId"] ?? throw new InvalidOperationException("ClientId not configured");
            var clientSecret = configuration["AzureAd:ClientSecret"] ?? throw new InvalidOperationException("ClientSecret not configured");

            var credential = new ClientSecretCredential(tenantId, clientId, clientSecret);
            _graphClient = new GraphServiceClient(httpClient, credential, new[] { "https://graph.microsoft.com/.default" });
        }

        /// <inheritdoc/>
        public async Task<JournaledEmail> GetEmailAsync(string userId, string messageId, CancellationToken cancellationToken = default)
        {
            _logger.LogInformation("Fetching email for User={UserId}, Message={MessageId}", userId, messageId);
            _telemetry.TrackEvent("GraphEmail_Fetch_Started", new Dictionary<string, string>
            {
                { "UserId", userId }, { "MessageId", messageId }
            });

            try
            {
                var message = await _graphClient.Users[userId].Messages[messageId].GetAsync(options =>
                {
                    options.QueryParameters.Select = new[]
                    {
                        "id","subject","sender","toRecipients","ccRecipients","bccRecipients",
                        "receivedDateTime","sentDateTime","body","bodyPreview","internetMessageId","internetMessageHeaders"
                    };
                }, cancellationToken);

                if (message == null)
                    throw new Exception($"Message {messageId} not found for user {userId}");

                var email = new JournaledEmail
                {
                    Id = message.Id!,
                    InternetMessageId = message.InternetMessageId!,
                    Subject = message.Subject!,
                    Sender = message.Sender?.EmailAddress?.Address!,
                    ToRecipients = JoinEmails(message.ToRecipients),
                    CcRecipients = JoinEmails(message.CcRecipients),
                    BccRecipients = JoinEmails(message.BccRecipients),
                    ReceivedDate = message.ReceivedDateTime?.DateTime,
                    SentDate = message.SentDateTime?.DateTime,
                    BodyPreview = message.BodyPreview!,
                    Body = message.Body?.Content!,
                    BodyContentType = message.Body?.ContentType?.ToString()!,
                    RawHeaders = ExtractHeaders(message.InternetMessageHeaders),
                    JournaledUser = userId,
                    Direction = DetermineDirection(message, userId)
                };

                _telemetry.TrackEvent("GraphEmail_Fetch_Completed", new Dictionary<string, string>
                {
                    { "UserId", userId }, { "MessageId", messageId }
                });

                return email;
            }
            catch (Microsoft.Graph.Models.ODataErrors.ODataError ex)
            {
                _logger.LogError(ex, "❌ Graph API error fetching email. User={UserId}, Message={MessageId}, StatusCode={StatusCode}, ErrorCode={ErrorCode}",
                    userId, messageId, ex.ResponseStatusCode, ex.Error?.Code);

                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "UserId", userId },
                    { "MessageId", messageId },
                    { "StatusCode", ex.ResponseStatusCode.ToString() },
                    { "ErrorCode", ex.Error?.Code ?? "Unknown" },
                    { "IsTransient", _errorClassifier.IsTransient(ex).ToString() }
                });

                throw _errorClassifier.Classify(ex, $"Fetch email {messageId}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Unexpected error fetching email. User={UserId}, Message={MessageId}", userId, messageId);

                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "UserId", userId },
                    { "MessageId", messageId },
                    { "IsTransient", _errorClassifier.IsTransient(ex).ToString() }
                });

                throw _errorClassifier.Classify(ex, $"Fetch email {messageId}");
            }
        }

        private static string JoinEmails(IEnumerable<Recipient>? recipients)
            => recipients == null ? string.Empty : string.Join(", ", recipients.Select(r => r.EmailAddress?.Address));

        private static string ExtractHeaders(IEnumerable<InternetMessageHeader>? headers)
        {
            if (headers == null) return string.Empty;
            var sb = new StringBuilder();
            foreach (var header in headers) sb.AppendLine($"{header.Name}: {header.Value}");
            return sb.ToString();
        }

        private static string DetermineDirection(Message message, string userId)
        {
            var sender = message.Sender?.EmailAddress?.Address?.ToLower();
            return sender == null ? "Unknown" :
                   sender.Contains(userId.ToLower()) ? "Outbound" : "Inbound";
        }
    }
}