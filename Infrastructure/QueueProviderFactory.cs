using System;
using MailJournalProcessorFunctionApp.Interfaces;
using MailJournalProcessorFunctionApp.Services.QueueProviders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MailJournalProcessorFunctionApp.Infrastructure
{
    /// <summary>  
    /// Factory for creating queue service instances based on configuration.  
    /// </summary>  
    public class QueueProviderFactory
    {
        private readonly IConfiguration _config;
        private readonly ILoggerFactory _loggerFactory;
        private readonly ICustomTelemetry _telemetry;

        public QueueProviderFactory(
            IConfiguration config,
            ILoggerFactory loggerFactory,
            ICustomTelemetry telemetry)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
            _telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));
        }

        /// <summary>  
        /// Creates the appropriate queue service based on configuration.  
        /// </summary>  
        public IQueueService CreateQueueService()
        {
            var queueProviderType = _config["QueueProviderType"]?.ToLowerInvariant() ?? "azurestoragequeue";

            return queueProviderType switch
            {
                "azurestoragequeue" => new AzureStorageQueueService(
                    _config,
                    _loggerFactory.CreateLogger<AzureStorageQueueService>(),
                    _telemetry),

                "azureservicebus" => new AzureServiceBusQueueService(
                    _config,
                    _loggerFactory.CreateLogger<AzureServiceBusQueueService>(),
                    _telemetry),

                "rabbitmq" => new RabbitMqQueueService(
                    _config,
                    _loggerFactory.CreateLogger<RabbitMqQueueService>(),
                    _telemetry),

                _ => throw new NotSupportedException(
                    $"Queue provider type '{queueProviderType}' is not supported. " +
                    "Valid values: AzureStorageQueue, AzureServiceBus, RabbitMQ")
            };
        }
    }
}