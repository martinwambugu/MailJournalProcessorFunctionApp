using System;

namespace MailJournalProcessorFunctionApp.Exceptions
{
    /// <summary>
    /// Represents a transient error that may succeed if retried.
    /// Examples: network timeouts, rate limiting (429), database connection pool exhaustion.
    /// </summary>
    public class TransientException : Exception
    {
        /// <summary>
        /// Gets the error code associated with this exception.
        /// </summary>
        public string ErrorCode { get; }

        /// <summary>
        /// Gets the HTTP status code if applicable.
        /// </summary>
        public int? StatusCode { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="TransientException"/> class.
        /// </summary>
        /// <param name="message">The error message.</param>
        /// <param name="innerException">The inner exception.</param>
        /// <param name="errorCode">The error code.</param>
        /// <param name="statusCode">The HTTP status code if applicable.</param>
        public TransientException(
            string message,
            Exception? innerException = null,
            string? errorCode = null,
            int? statusCode = null)
            : base(message, innerException)
        {
            ErrorCode = errorCode ?? "TRANSIENT_ERROR";
            StatusCode = statusCode;
        }
    }
}
