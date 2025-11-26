using System;

namespace MailJournalProcessorFunctionApp.Models
{
    /// <summary>  
    /// Represents a journaled email stored in PostgreSQL table <c>journaledemails</c>.  
    /// </summary>  
    public class JournaledEmail
    {
        public string Id { get; set; } = default!;
        public string InternetMessageId { get; set; } = default!;
        public string Subject { get; set; } = default!;
        public string Sender { get; set; } = default!;
        public string ToRecipients { get; set; } = default!;
        public string CcRecipients { get; set; } = default!;
        public string BccRecipients { get; set; } = default!;
        public DateTime? ReceivedDate { get; set; }
        public DateTime? SentDate { get; set; }
        public string BodyPreview { get; set; } = default!;
        public string Body { get; set; } = default!;
        public string BodyContentType { get; set; } = default!;
        public string BlobStorageUrl { get; set; } = default!;
        public string Direction { get; set; } = default!;
        public string JournaledUser { get; set; } = default!;
        public string RawHeaders { get; set; } = default!;
        public DateTime ProcessingTimestamp { get; set; } = DateTime.UtcNow;
    }
}