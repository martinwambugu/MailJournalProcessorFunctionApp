using MailJournalProcessorFunctionApp.Exceptions;
using MailJournalProcessorFunctionApp.Interfaces;
using Microsoft.Graph.Models;
using Npgsql;
using System;
using System.Net;

namespace MailJournalProcessorFunctionApp.Services
{
    /// <summary>
    /// Classifies exceptions as transient or permanent based on error codes and exception types.
    /// </summary>
    public class ErrorClassifier : IErrorClassifier
    {
        /// <inheritdoc/>
        public bool IsTransient(Exception exception)
        {
            return exception switch
            {
                // Network & Infrastructure
                TimeoutException => true,
                TaskCanceledException => true,
                OperationCanceledException => false, // User-initiated, not retriable

                // Graph API (Microsoft.Graph.Models.ODataErrors.ODataError)
                Microsoft.Graph.Models.ODataErrors.ODataError odataError => IsTransientGraphError(odataError),

                // PostgreSQL (Npgsql)
                NpgsqlException npg => IsTransientPostgresError(npg),

                // Azure Storage/Service Bus
                Azure.RequestFailedException az => IsTransientAzureError(az),

                // RabbitMQ (typically wrapped in other exceptions)
                RabbitMQ.Client.Exceptions.BrokerUnreachableException => true,
                RabbitMQ.Client.Exceptions.OperationInterruptedException => true,

                // Already classified
                TransientException => true,
                PermanentException => false,

                _ => false // Unknown = permanent (fail-safe)
            };
        }

        /// <inheritdoc/>
        public Exception Classify(Exception exception, string context)
        {
            if (exception is TransientException || exception is PermanentException)
                return exception; // Already classified

            if (IsTransient(exception))
            {
                return new TransientException(
                    $"Transient error in {context}: {exception.Message}",
                    exception,
                    ExtractErrorCode(exception),
                    ExtractStatusCode(exception));
            }

            return new PermanentException(
                $"Permanent error in {context}: {exception.Message}",
                exception,
                ExtractErrorCode(exception),
                ExtractStatusCode(exception));
        }

        private bool IsTransientGraphError(Microsoft.Graph.Models.ODataErrors.ODataError odataError)
        {
            // Extract response status code if available
            var statusCode = odataError.ResponseStatusCode;

            return statusCode switch
            {
                (int)HttpStatusCode.RequestTimeout => true,        // 408
                (int)HttpStatusCode.TooManyRequests => true,       // 429 - Rate limiting
                (int)HttpStatusCode.InternalServerError => true,   // 500
                (int)HttpStatusCode.BadGateway => true,            // 502
                (int)HttpStatusCode.ServiceUnavailable => true,    // 503
                (int)HttpStatusCode.GatewayTimeout => true,        // 504

                (int)HttpStatusCode.Unauthorized => false,         // 401 - Auth failure
                (int)HttpStatusCode.Forbidden => false,            // 403 - Permission denied
                (int)HttpStatusCode.NotFound => false,             // 404 - Resource doesn't exist
                (int)HttpStatusCode.BadRequest => false,           // 400 - Malformed request

                _ => false
            };
        }

        private bool IsTransientPostgresError(NpgsqlException npgException)
        {
            // PostgreSQL error codes: https://www.postgresql.org/docs/current/errcodes-appendix.html
            return npgException.SqlState switch
            {
                // Connection errors (Class 08)
                "08000" => true, // connection_exception
                "08003" => true, // connection_does_not_exist
                "08006" => true, // connection_failure
                "08001" => true, // sqlclient_unable_to_establish_sqlconnection

                // Insufficient resources (Class 53)
                "53000" => true, // insufficient_resources
                "53100" => true, // disk_full
                "53200" => true, // out_of_memory
                "53300" => true, // too_many_connections

                // Operator intervention (Class 57)
                "57P03" => true, // cannot_connect_now

                // Constraint violations (Class 23) - PERMANENT
                "23000" => false, // integrity_constraint_violation
                "23001" => false, // restrict_violation
                "23502" => false, // not_null_violation
                "23503" => false, // foreign_key_violation
                "23505" => false, // unique_violation
                "23514" => false, // check_violation

                // Data exceptions (Class 22) - PERMANENT
                "22000" => false, // data_exception
                "22001" => false, // string_data_right_truncation
                "22003" => false, // numeric_value_out_of_range

                _ => false // Unknown = permanent (fail-safe)
            };
        }

        private bool IsTransientAzureError(Azure.RequestFailedException azureException)
        {
            return azureException.Status switch
            {
                408 => true, // Request Timeout
                429 => true, // Too Many Requests
                500 => true, // Internal Server Error
                502 => true, // Bad Gateway
                503 => true, // Service Unavailable
                504 => true, // Gateway Timeout

                401 => false, // Unauthorized
                403 => false, // Forbidden
                404 => false, // Not Found
                400 => false, // Bad Request

                _ => false
            };
        }

        private string? ExtractErrorCode(Exception exception)
        {
            return exception switch
            {
                Microsoft.Graph.Models.ODataErrors.ODataError odata => odata.Error?.Code,
                NpgsqlException npg => npg.SqlState,
                Azure.RequestFailedException az => az.ErrorCode,
                _ => exception.GetType().Name
            };
        }

        private int? ExtractStatusCode(Exception exception)
        {
            return exception switch
            {
                Microsoft.Graph.Models.ODataErrors.ODataError odata => odata.ResponseStatusCode,
                Azure.RequestFailedException az => az.Status,
                _ => null
            };
        }
    }
}
