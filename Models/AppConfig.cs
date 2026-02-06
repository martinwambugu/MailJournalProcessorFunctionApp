using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MailJournalProcessorFunctionApp.Models
{
    /// <summary>  
    /// Central configuration model for MailJournalProcessorFunctionApp.  
    /// Supports multiple queue and storage providers via configuration.  
    /// </summary>  
    public class AppConfig
    {
        #region Graph API Configuration  

        /// <summary>  
        /// Azure AD tenant ID used for Microsoft Graph authentication.  
        /// </summary>  
        public string TenantId { get; set; } = string.Empty;

        /// <summary>  
        /// Azure AD application (client) ID used for Microsoft Graph authentication.  
        /// </summary>  
        public string ClientId { get; set; } = string.Empty;

        /// <summary>  
        /// Azure AD application client secret used for Microsoft Graph authentication.  
        /// </summary>  
        public string ClientSecret { get; set; } = string.Empty;

        #endregion

        #region Queue Provider Configuration  

        /// <summary>  
        /// Queue provider type. Valid values: "AzureStorageQueue", "AzureServiceBus", "RabbitMQ".  
        /// </summary>  
        public string QueueProviderType { get; set; } = "AzureStorageQueue";

        /// <summary>  
        /// Azure Storage Queue connection string (used when QueueProviderType = "AzureStorageQueue").  
        /// </summary>  
        public string AzureStorageQueueConnectionString { get; set; } = string.Empty;

        /// <summary>  
        /// Azure Storage Queue name (used when QueueProviderType = "AzureStorageQueue").  
        /// </summary>  
        public string AzureStorageQueueName { get; set; } = "blob-processing-queue";

        /// <summary>  
        /// Azure Service Bus connection string (used when QueueProviderType = "AzureServiceBus").  
        /// </summary>  
        public string AzureServiceBusConnectionString { get; set; } = string.Empty;

        /// <summary>  
        /// Azure Service Bus queue name (used when QueueProviderType = "AzureServiceBus").  
        /// </summary>  
        public string AzureServiceBusQueueName { get; set; } = "email-processing-queue";

        /// <summary>  
        /// RabbitMQ host address (used when QueueProviderType = "RabbitMQ").  
        /// </summary>  
        public string RabbitMqHost { get; set; } = "localhost";

        /// <summary>  
        /// RabbitMQ port (default: 5672).  
        /// </summary>  
        public int RabbitMqPort { get; set; } = 5672;

        /// <summary>  
        /// RabbitMQ username.  
        /// </summary>  
        public string RabbitMqUsername { get; set; } = "guest";

        /// <summary>  
        /// RabbitMQ password.  
        /// </summary>  
        public string RabbitMqPassword { get; set; } = "guest";

        /// <summary>  
        /// RabbitMQ queue name (used when QueueProviderType = "RabbitMQ").  
        /// </summary>  
        public string RabbitMqQueueName { get; set; } = "email-export-queue";

        #endregion

        #region Storage Provider Configuration  

        /// <summary>  
        /// Storage provider type. Valid values: "AzureBlob", "MinIO".  
        /// </summary>  
        public string StorageProviderType { get; set; } = "AzureBlob";

        /// <summary>  
        /// Azure Blob Storage connection string (used when StorageProviderType = "AzureBlob").  
        /// </summary>  
        public string AzureBlobConnectionString { get; set; } = string.Empty;

        /// <summary>  
        /// Azure Blob container name (used when StorageProviderType = "AzureBlob").  
        /// </summary>  
        public string AzureBlobContainerName { get; set; } = "journaled-mails";

        /// <summary>  
        /// MinIO endpoint (used when StorageProviderType = "MinIO").  
        /// Example: "localhost:9000" or "minio.example.com".  
        /// </summary>  
        public string MinioEndpoint { get; set; } = string.Empty;

        /// <summary>  
        /// MinIO access key (used when StorageProviderType = "MinIO").  
        /// </summary>  
        public string MinioAccessKey { get; set; } = string.Empty;

        /// <summary>  
        /// MinIO secret key (used when StorageProviderType = "MinIO").  
        /// </summary>  
        public string MinioSecretKey { get; set; } = string.Empty;

        /// <summary>  
        /// MinIO bucket name (used when StorageProviderType = "MinIO").  
        /// </summary>  
        public string MinioBucketName { get; set; } = "journaled-mails";

        /// <summary>
        /// MinIO use SSL (default: true for production).
        /// </summary>
        public bool MinioUseSSL { get; set; } = true;

        #endregion

        #region Resilience Policy Configuration

        /// <summary>
        /// Circuit breaker failure threshold (number of consecutive failures before opening).
        /// Default: 5
        /// </summary>
        public int CircuitBreakerFailureThreshold { get; set; } = 5;

        /// <summary>
        /// Circuit breaker open duration (seconds).
        /// Default: 30 seconds
        /// </summary>
        public int CircuitBreakerOpenDurationSeconds { get; set; } = 30;

        /// <summary>
        /// Retry policy max attempts.
        /// Default: 3
        /// </summary>
        public int RetryMaxAttempts { get; set; } = 3;

        /// <summary>
        /// Retry policy median first delay (milliseconds).
        /// Used for exponential backoff with jitter.
        /// Default: 1000ms (1 second)
        /// </summary>
        public int RetryMedianFirstDelayMs { get; set; } = 1000;

        /// <summary>
        /// Rate limiter permits per window.
        /// Default: 100 requests
        /// </summary>
        public int RateLimitPermits { get; set; } = 100;

        /// <summary>
        /// Rate limiter window duration (seconds).
        /// Default: 60 seconds (100 requests per minute)
        /// </summary>
        public int RateLimitWindowSeconds { get; set; } = 60;

        #endregion
    }
}
