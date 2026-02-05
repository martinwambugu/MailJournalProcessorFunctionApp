using MailJournalProcessorFunctionApp.Infrastructure;
using MailJournalProcessorFunctionApp.Interfaces;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace MailJournalProcessorFunctionApp.Functions
{
    /// <summary>  
    /// Health check endpoint for monitoring and orchestration.  
    /// </summary>  
    public class HealthCheckFunction : BaseFunction
    {
        private readonly IDbConnectionFactory _dbFactory;

        public HealthCheckFunction(
            IDbConnectionFactory dbFactory,
            ILogger<HealthCheckFunction> logger,
            ICustomTelemetry telemetry)
            : base(logger, telemetry)
        {
            _dbFactory = dbFactory ?? throw new ArgumentNullException(nameof(dbFactory));
        }

        [Function("HealthCheck")]
        public async Task<HttpResponseData> Run(
            [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "health")] HttpRequestData req,
            CancellationToken cancellationToken)
        {
            LogStart(nameof(HealthCheckFunction));

            var health = new Dictionary<string, object>
            {
                { "status", "healthy" },
                { "timestamp", DateTime.UtcNow },
                { "checks", new Dictionary<string, string>() }
            };

            var checks = (Dictionary<string, string>)health["checks"];

            // Check PostgreSQL  
            try
            {
                using var conn = await _dbFactory.CreateConnectionAsync(cancellationToken);
                checks["postgresql"] = "healthy";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ PostgreSQL health check failed");
                checks["postgresql"] = $"unhealthy: {ex.Message}";
                health["status"] = "degraded";
            }

            var statusCode = health["status"].ToString() == "healthy" ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable;

            var response = req.CreateResponse(statusCode);
            await response.WriteAsJsonAsync(health, cancellationToken: cancellationToken);

            LogEnd(nameof(HealthCheckFunction), health);

            return response;
        }
    }
}