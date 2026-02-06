using System;

namespace MailJournalProcessorFunctionApp.Exceptions
{
    /// <summary>
    /// Represents a permanent error that will not succeed if retried.
    /// Examples: 401 Unauthorized, 404 Not Found, malformed data, constraint violations.
    /// </summary>
    public class PermanentException : Exception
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
        /// Initializes a new instance of the <see cref="PermanentException"/> class.
        /// </summary>
        /// <param name="message">The error message.</param>
        /// <param name="innerException">The inner exception.</param>
        /// <param name="errorCode">The error code.</param>
        /// <param name="statusCode">The HTTP status code if applicable.</param>
        public PermanentException(
            string message,
            Exception? innerException = null,
            string? errorCode = null,
            int? statusCode = null)
            : base(message, innerException)
        {
            ErrorCode = errorCode ?? "PERMANENT_ERROR";
            StatusCode = statusCode;
        }
    }
}
