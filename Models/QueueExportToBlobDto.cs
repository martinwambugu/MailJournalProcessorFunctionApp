namespace MailJournalProcessorFunctionApp.Models
{
    /// <summary>  
    /// Represents metadata sent to the blob‑processing queue for export.  
    /// </summary>  
    public class QueueExportToBlobDto
    {
        /// <summary>Unique identifier of the journaled email.</summary>  
        public string Id { get; set; } = default!;

        /// <summary>Email address of the user whose message is journaled.</summary>  
        public string JournaledUser { get; set; } = default!;
    }
}