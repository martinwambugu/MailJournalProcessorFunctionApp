using MailJournalProcessorFunctionApp.Models;
using System.Threading;
using System.Threading.Tasks;

namespace MailJournalProcessorFunctionApp.Interfaces
{
    /// <summary>  
    /// Defines persistence operations for <see cref="JournaledEmail"/> entities.  
    /// </summary>  
    public interface IEmailRepository
    {
        /// <summary>  
        /// Inserts a journaled email record into PostgreSQL.  
        /// </summary>  
        /// <param name="email">Email entity to persist.</param>  
        /// <param name="cancellationToken">Cancellation token.</param>  
        Task InsertAsync(JournaledEmail email, CancellationToken cancellationToken = default);

        /// <summary>  
        /// Checks if a journaled email already exists by message ID.  
        /// </summary>  
        /// <param name="id">Email message identifier.</param>  
        /// <param name="cancellationToken">Cancellation token.</param>  
        /// <returns>True if the email exists; otherwise false.</returns>  
        Task<bool> ExistsAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>  
        /// Updates the blob storage URL for an existing journaled email.  
        /// </summary>  
        /// <param name="id">Email message identifier.</param>  
        /// <param name="blobUrl">Blob storage URL.</param>  
        /// <param name="cancellationToken">Cancellation token.</param>  
        Task UpdateBlobUrlAsync(string id, string blobUrl, CancellationToken cancellationToken = default);

        /// <summary>  
        /// Retrieves a journaled email by its ID.  
        /// </summary>  
        /// <param name="id">Email message identifier.</param>  
        /// <param name="cancellationToken">Cancellation token.</param>  
        /// <returns>The journaled email or null if not found.</returns>  
        Task<JournaledEmail?> GetByIdAsync(string id, CancellationToken cancellationToken = default);
    }
}