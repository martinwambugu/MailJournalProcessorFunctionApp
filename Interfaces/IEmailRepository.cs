using MailJournalProcessorFunctionApp.Models;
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
        Task InsertAsync(JournaledEmail email);

        /// <summary>  
        /// Checks if a journaled email already exists by message ID.  
        /// </summary>  
        /// <param name="id">Email message identifier.</param>  
        /// <returns>True if the email exists; otherwise false.</returns>  
        Task<bool> ExistsAsync(string id);
    }
}