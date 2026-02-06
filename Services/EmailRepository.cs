using MailJournalProcessorFunctionApp.Interfaces;
using MailJournalProcessorFunctionApp.Models;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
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
        private readonly IErrorClassifier _errorClassifier;

        public EmailRepository(
            IDbConnectionFactory dbFactory,
            ILogger<EmailRepository> logger,
            ICustomTelemetry telemetry,
            IErrorClassifier errorClassifier)
        {
            _dbFactory = dbFactory ?? throw new ArgumentNullException(nameof(dbFactory));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));
            _errorClassifier = errorClassifier ?? throw new ArgumentNullException(nameof(errorClassifier));
        }

        /// <inheritdoc/>  
        public async Task InsertAsync(JournaledEmail email, CancellationToken cancellationToken = default)
        {
            if (email == null)
                throw new ArgumentNullException(nameof(email));

            const string sql = @"
                INSERT INTO journaledemails (
                    id, internetmessageid, subject, sender,
                    torecipients, ccrecipients, bccrecipients,
                    receiveddate, sentdate, bodypreview,
                    body, bodycontenttype, blobstorageurl, direction,
                    journaleduser, rawheaders, processingtimestamp
                ) VALUES (
                    @Id, @InternetMessageId, @Subject, @Sender,
                    @ToRecipients, @CcRecipients, @BccRecipients,
                    @ReceivedDate, @SentDate, @BodyPreview,
                    @Body, @BodyContentType, @BlobStorageUrl, @Direction,
                    @JournaledUser, @RawHeaders, @ProcessingTimestamp
                )
                ON CONFLICT (id) DO NOTHING
                RETURNING id;";

            var startTime = DateTime.UtcNow;

            try
            {
                _logger.LogInformation("📥 Inserting journaled email: {Id} for user: {User}",
                    email.Id, email.JournaledUser);

                // ✅ FIXED: Use CreateConnectionAsync instead of CreateConnection
                using var conn = await _dbFactory.CreateConnectionAsync(cancellationToken);

                var returnedId = await conn.QuerySingleOrDefaultAsync<string>(
                    new CommandDefinition(sql, email, cancellationToken: cancellationToken));

                if (returnedId == null)
                {
                    // Duplicate detected via ON CONFLICT - idempotent behavior
                    _logger.LogInformation("⚠️ Email already exists (duplicate skipped): {Id}", email.Id);

                    _telemetry.TrackEvent("JournaledEmail_Duplicate_Skipped", new Dictionary<string, string>
                    {
                        { "EmailId", email.Id },
                        { "User", email.JournaledUser }
                    });

                    return; // Success - idempotent
                }

                var duration = DateTime.UtcNow - startTime;

                _logger.LogInformation("✅ Successfully inserted journaled email: {Id} in {Duration}ms",
                    email.Id, duration.TotalMilliseconds);

                _telemetry.TrackEvent("JournaledEmail_Inserted", new Dictionary<string, string>
                {
                    { "EmailId", email.Id },
                    { "User", email.JournaledUser },
                    { "Direction", email.Direction },
                    { "DurationMs", duration.TotalMilliseconds.ToString("F2") }
                });

                _telemetry.TrackMetric("EmailRepository_Insert_Duration", duration.TotalMilliseconds);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("⚠️ Insert operation cancelled for email: {Id}", email.Id);

                _telemetry.TrackEvent("JournaledEmail_Insert_Cancelled", new Dictionary<string, string>
                {
                    { "EmailId", email.Id },
                    { "User", email.JournaledUser }
                });

                throw;
            }
            catch (NpgsqlException ex) when (ex.SqlState == "23505")
            {
                // PostgreSQL error code 23505 = unique_violation
                // This path should not be reached due to ON CONFLICT, but handle defensively
                _logger.LogInformation("⚠️ Duplicate email detected (constraint): {Id}", email.Id);

                _telemetry.TrackEvent("JournaledEmail_Duplicate_Constraint", new Dictionary<string, string>
                {
                    { "EmailId", email.Id },
                    { "User", email.JournaledUser },
                    { "SqlState", ex.SqlState }
                });

                return; // Treat as success - idempotent
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "❌ Database error inserting journaled email: {Id}. Error Code: {ErrorCode}, SqlState: {SqlState}",
                    email.Id, ex.ErrorCode, ex.SqlState);

                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "EmailId", email.Id },
                    { "User", email.JournaledUser },
                    { "ErrorCode", ex.ErrorCode.ToString() },
                    { "SqlState", ex.SqlState ?? "Unknown" },
                    { "Operation", "Insert" },
                    { "IsTransient", _errorClassifier.IsTransient(ex).ToString() }
                });

                throw _errorClassifier.Classify(ex, $"Insert email {email.Id}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Unexpected error inserting journaled email: {Id}", email.Id);

                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "EmailId", email.Id },
                    { "User", email.JournaledUser },
                    { "Operation", "Insert" }
                });

                throw;
            }
        }

        /// <inheritdoc/>  
        public async Task<bool> ExistsAsync(string id, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Email ID cannot be null or empty", nameof(id));

            const string sql = @"SELECT COUNT(1) FROM journaledemails WHERE id = @Id;";

            var startTime = DateTime.UtcNow;

            try
            {
                _logger.LogDebug("🔎 Checking existence for email: {Id}", id);

                // ✅ FIXED: Use CreateConnectionAsync instead of CreateConnection  
                using var conn = await _dbFactory.CreateConnectionAsync(cancellationToken);

                var count = await conn.ExecuteScalarAsync<int>(
                    new CommandDefinition(sql, new { Id = id }, cancellationToken: cancellationToken));

                bool exists = count > 0;
                var duration = DateTime.UtcNow - startTime;

                _logger.LogInformation("🔎 Email existence check for {Id}: {Exists} in {Duration}ms",
                    id, exists, duration.TotalMilliseconds);

                _telemetry.TrackEvent("JournaledEmail_ExistenceChecked", new Dictionary<string, string>
                {
                    { "MessageId", id },
                    { "Exists", exists.ToString() },
                    { "DurationMs", duration.TotalMilliseconds.ToString("F2") }
                });

                _telemetry.TrackMetric("EmailRepository_ExistsCheck_Duration", duration.TotalMilliseconds);

                return exists;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("⚠️ Existence check cancelled for email: {Id}", id);

                _telemetry.TrackEvent("JournaledEmail_ExistsCheck_Cancelled", new Dictionary<string, string>
                {
                    { "MessageId", id }
                });

                throw;
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "❌ Database error checking existence for email: {Id}. Error Code: {ErrorCode}, SqlState: {SqlState}",
                    id, ex.ErrorCode, ex.SqlState);

                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "MessageId", id },
                    { "ErrorCode", ex.ErrorCode.ToString() },
                    { "SqlState", ex.SqlState ?? "Unknown" },
                    { "Operation", "ExistsCheck" },
                    { "IsTransient", _errorClassifier.IsTransient(ex).ToString() }
                });

                throw _errorClassifier.Classify(ex, $"Check existence for email {id}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Unexpected error checking existence for email: {Id}", id);

                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "MessageId", id },
                    { "Operation", "ExistsCheck" }
                });

                throw;
            }
        }

        /// <inheritdoc/>  
        public async Task UpdateBlobUrlAsync(string id, string blobUrl, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Email ID cannot be null or empty", nameof(id));

            if (string.IsNullOrWhiteSpace(blobUrl))
                throw new ArgumentException("Blob URL cannot be null or empty", nameof(blobUrl));

            const string sql = @"  
                UPDATE journaledemails   
                SET blobstorageurl = @BlobUrl   
                WHERE id = @Id;";

            var startTime = DateTime.UtcNow;

            try
            {
                _logger.LogInformation("🔄 Updating blob URL for email: {Id}", id);

                // ✅ FIXED: Use CreateConnectionAsync instead of CreateConnection  
                using var conn = await _dbFactory.CreateConnectionAsync(cancellationToken);

                var rowsAffected = await conn.ExecuteAsync(
                    new CommandDefinition(sql, new { Id = id, BlobUrl = blobUrl }, cancellationToken: cancellationToken));

                if (rowsAffected == 0)
                {
                    throw new InvalidOperationException($"No email found with ID: {id}");
                }

                var duration = DateTime.UtcNow - startTime;

                _logger.LogInformation("✅ Successfully updated blob URL for email: {Id} in {Duration}ms",
                    id, duration.TotalMilliseconds);

                _telemetry.TrackEvent("JournaledEmail_BlobUrl_Updated", new Dictionary<string, string>
                {
                    { "EmailId", id },
                    { "BlobUrl", blobUrl },
                    { "DurationMs", duration.TotalMilliseconds.ToString("F2") }
                });

                _telemetry.TrackMetric("EmailRepository_UpdateBlobUrl_Duration", duration.TotalMilliseconds);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("⚠️ Update blob URL cancelled for email: {Id}", id);

                _telemetry.TrackEvent("JournaledEmail_UpdateBlobUrl_Cancelled", new Dictionary<string, string>
                {
                    { "EmailId", id }
                });

                throw;
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "❌ Database error updating blob URL for email: {Id}. Error Code: {ErrorCode}, SqlState: {SqlState}",
                    id, ex.ErrorCode, ex.SqlState);

                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "EmailId", id },
                    { "BlobUrl", blobUrl },
                    { "ErrorCode", ex.ErrorCode.ToString() },
                    { "SqlState", ex.SqlState ?? "Unknown" },
                    { "Operation", "UpdateBlobUrl" },
                    { "IsTransient", _errorClassifier.IsTransient(ex).ToString() }
                });

                throw _errorClassifier.Classify(ex, $"Update blob URL for email {id}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Unexpected error updating blob URL for email: {Id}", id);

                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "EmailId", id },
                    { "BlobUrl", blobUrl },
                    { "Operation", "UpdateBlobUrl" }
                });

                throw;
            }
        }

        /// <inheritdoc/>  
        public async Task<JournaledEmail?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Email ID cannot be null or empty", nameof(id));

            const string sql = @"  
                SELECT * FROM journaledemails WHERE id = @Id;";

            var startTime = DateTime.UtcNow;

            try
            {
                _logger.LogDebug("📖 Retrieving email: {Id}", id);

                // ✅ FIXED: Use CreateConnectionAsync instead of CreateConnection  
                using var conn = await _dbFactory.CreateConnectionAsync(cancellationToken);

                var email = await conn.QuerySingleOrDefaultAsync<JournaledEmail>(
                    new CommandDefinition(sql, new { Id = id }, cancellationToken: cancellationToken));

                var duration = DateTime.UtcNow - startTime;

                if (email != null)
                {
                    _logger.LogInformation("✅ Retrieved email: {Id} in {Duration}ms", id, duration.TotalMilliseconds);
                }
                else
                {
                    _logger.LogWarning("⚠️ Email not found: {Id}", id);
                }

                _telemetry.TrackEvent("JournaledEmail_Retrieved", new Dictionary<string, string>
                {
                    { "EmailId", id },
                    { "Found", (email != null).ToString() },
                    { "DurationMs", duration.TotalMilliseconds.ToString("F2") }
                });

                _telemetry.TrackMetric("EmailRepository_GetById_Duration", duration.TotalMilliseconds);

                return email;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("⚠️ Get email cancelled: {Id}", id);

                _telemetry.TrackEvent("JournaledEmail_Get_Cancelled", new Dictionary<string, string>
                {
                    { "EmailId", id }
                });

                throw;
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "❌ Database error retrieving email: {Id}. Error Code: {ErrorCode}, SqlState: {SqlState}",
                    id, ex.ErrorCode, ex.SqlState);

                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "EmailId", id },
                    { "ErrorCode", ex.ErrorCode.ToString() },
                    { "SqlState", ex.SqlState ?? "Unknown" },
                    { "Operation", "GetById" },
                    { "IsTransient", _errorClassifier.IsTransient(ex).ToString() }
                });

                throw _errorClassifier.Classify(ex, $"Retrieve email {id}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Unexpected error retrieving email: {Id}", id);

                _telemetry.TrackException(ex, new Dictionary<string, string>
                {
                    { "EmailId", id },
                    { "Operation", "GetById" }
                });

                throw;
            }
        }
    }
}