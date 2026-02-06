using System;

namespace MailJournalProcessorFunctionApp.Interfaces
{
    /// <summary>
    /// Classifies exceptions as transient (retriable) or permanent (fatal).
    /// </summary>
    public interface IErrorClassifier
    {
        /// <summary>
        /// Determines if an exception represents a transient error that should be retried.
        /// </summary>
        /// <param name="exception">The exception to classify.</param>
        /// <returns>True if the exception is transient and should be retried; otherwise, false.</returns>
        bool IsTransient(Exception exception);

        /// <summary>
        /// Wraps an exception in the appropriate exception type (TransientException or PermanentException).
        /// </summary>
        /// <param name="exception">The exception to classify.</param>
        /// <param name="context">The context in which the exception occurred.</param>
        /// <returns>A classified exception (TransientException or PermanentException).</returns>
        Exception Classify(Exception exception, string context);
    }
}
