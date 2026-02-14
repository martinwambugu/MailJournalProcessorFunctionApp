namespace MailJournalProcessorFunctionApp.Models
{
    /// <summary>  
    /// Represents metadata sent to the blob-export queue for export.  
    /// Property names match MailExportFunctionApp JournalMessage for compatibility.  
    /// </summary>  
    public class QueueExportToBlobDto
    {
        /// <summary>Graph user ID (Azure AD object id / mailbox owner).</summary>  
        public string UserId { get; set; } = default!;

        /// <summary>Graph message ID (unique per message).</summary>  
        public string MessageId { get; set; } = default!;
    }
}