using System;

namespace MailJournalProcessorFunctionApp.Models
{
    /// <summary>  
    /// Represents the payload received from the email‑processing queue.  
    /// </summary>  
    public class EmailFetchRequest
    {
        /// <summary>Unique notification ID associated with the event.</summary>  
        public string NotificationId { get; set; } = default!;

        /// <summary>Azure AD user ID for whom the email was received.</summary>  
        public string UserId { get; set; } = default!;

        /// <summary>Microsoft Graph message ID to fetch.</summary>  
        public string MessageId { get; set; } = default!;
    }
}