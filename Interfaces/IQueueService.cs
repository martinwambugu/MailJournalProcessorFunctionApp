using System.Threading.Tasks;

namespace MailJournalProcessorFunctionApp.Interfaces
{
    /// <summary>  
    /// Defines operations for enqueuing messages to Azure Storage Queues.  
    /// </summary>  
    public interface IQueueService
    {
        /// <summary>  
        /// Enqueues a message to the blob-export queue for processing.  
        /// </summary>  
        /// <param name="journaledUser">The email address of the user whose email is being exported.</param>  
        /// <param name="emailId">The unique identifier of the journaled email.</param>  
        /// <returns>A task representing the asynchronous operation.</returns>  
        Task EnqueueBlobExportAsync(string journaledUser, string emailId, CancellationToken cancellationToken = default);

        /// <summary>  
        /// Enqueues a message to the email-processing queue.  
        /// </summary>  
        /// <param name="notificationId">Unique notification ID from Graph webhook.</param>  
        /// <param name="userId">Azure AD User ID.</param>  
        /// <param name="messageId">Microsoft Graph message ID.</param>  
        /// <returns>A task representing the asynchronous operation.</returns>  
        Task EnqueueEmailProcessingAsync(string notificationId, string userId, string messageId, CancellationToken cancellationToken = default);
    }
}