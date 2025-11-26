using MailJournalProcessorFunctionApp.Interfaces;
using MailJournalProcessorFunctionApp.Models;
using Dapper;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MailJournalProcessorFunctionApp.Services
{
    /// <summary>  
    /// Provides PostgreSQL persistence for journaled emails using Dapper.  
    /// </summary>  
    public class EmailRepository : IEmailRepository
    {
        private readonly IDbConnectionFactory _dbFactory;
        private readonly ILogger<EmailRepository> _logger;
        private readonly ICustomTelemetry _telemetry;

        public EmailRepository(IDbConnectionFactory dbFactory, ILogger<EmailRepository> logger, ICustomTelemetry telemetry)
        {
            _dbFactory = dbFactory;
            _logger = logger;
            _telemetry = telemetry;
        }

        /// <inheritdoc/>  
        public async Task InsertAsync(JournaledEmail email)
        {
            const string sql = @"  
                INSERT INTO ""journaledemails"" (  
                    ""id"", ""internetmessageid"", ""subject"", ""sender"",  
                    ""torecipients"", ""ccrecipients"", ""bccrecipients"",  
                    ""receiveddate"", ""sentdate"", ""bodypreview"",  
                    ""body"", ""bodycontenttype"", ""blobstorageurl"", ""direction"",  
                    ""journaleduser"", ""rawheaders"", ""processingtimestamp""  
                ) VALUES (  
                    @Id, @InternetMessageId, @Subject, @Sender,  
                    @ToRecipients, @CcRecipients, @BccRecipients,  
                    @ReceivedDate, @SentDate, @BodyPreview,  
                    @Body, @BodyContentType, @BlobStorageUrl, @Direction,  
                    @JournaledUser, @RawHeaders, @ProcessingTimestamp  
                );";

            try
            {
                using var conn = _dbFactory.CreateConnection();
                await ((dynamic)conn).OpenAsync();
                await conn.ExecuteAsync(sql, email);

                _logger.LogInformation("📥 Inserted journaled email: {Id}", email.Id);
                _telemetry.TrackEvent("JournaledEmail_Inserted", new Dictionary<string, string>
                {
                    { "EmailId", email.Id },
                    { "User", email.JournaledUser }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Failed to insert journaled email: {Id}", email.Id);
                _telemetry.TrackException(ex, new Dictionary<string, string> { { "EmailId", email.Id } });
                throw;
            }
        }

        /// <inheritdoc/>  
        public async Task<bool> ExistsAsync(string id)
        {
            const string sql = @"SELECT COUNT(1) FROM ""journaledemails"" WHERE ""id"" = @Id;";
            try
            {
                using var conn = _dbFactory.CreateConnection();
                await ((dynamic)conn).OpenAsync();
                var count = await conn.ExecuteScalarAsync<int>(sql, new { Id = id });
                bool exists = count > 0;

                _logger.LogInformation("🔎 Checked existence for MessageId: {Id}, Exists={Exists}", id, exists);
                _telemetry.TrackEvent("JournaledEmail_ExistenceChecked", new Dictionary<string, string>
                {
                    { "MessageId", id },
                    { "Exists", exists.ToString() }
                });

                return exists;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error checking existence for email: {Id}", id);
                _telemetry.TrackException(ex, new Dictionary<string, string> { { "MessageId", id } });
                throw;
            }
        }
    }
}