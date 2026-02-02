using MailJournalProcessorFunctionApp.Models;
using System.Threading.Tasks;

namespace MailJournalProcessorFunctionApp.Interfaces
{
    /// <summary>  
    /// Defines operations for fetching email data from Microsoft Graph.  
    /// </summary>  
    public interface IGraphEmailService
    {
        /// <summary>  
        /// Retrieves a full email message from Microsoft Graph for a specific user.  
        /// </summary>  
        /// <param name="userId">Azure AD User ID.</param>  
        /// <param name="messageId">Email message ID.</param>  
        /// <param name="cancellationToken">Cancellation token.</param>  
        /// <returns>The populated <see cref="JournaledEmail"/>.</returns>  
        Task<JournaledEmail> GetEmailAsync(string userId, string messageId, CancellationToken cancellationToken = default);
    }
}