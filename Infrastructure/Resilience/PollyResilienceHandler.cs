using Microsoft.Extensions.Logging;
using Polly;
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MailJournalProcessorFunctionApp.Infrastructure.Resilience
{
    /// <summary>
    /// HTTP message handler that executes requests through Polly resilience policies.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This handler wraps all HTTP requests with retry, circuit breaker, and timeout policies.
    /// It's injected into the HttpClient pipeline via dependency injection.
    /// </para>
    /// </remarks>
    public class PollyResilienceHandler : DelegatingHandler
    {
        private readonly IAsyncPolicy<HttpResponseMessage> _policy;
        private readonly ILogger<PollyResilienceHandler> _logger;

        public PollyResilienceHandler(
            GraphApiResiliencePolicies policies,
            ILogger<PollyResilienceHandler> logger)
        {
            _policy = policies.Policy;
            _logger = logger;
        }

        /// <summary>
        /// Sends an HTTP request through the Polly resilience policy.
        /// </summary>
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            try
            {
                _logger.LogDebug("🔄 Executing HTTP request through Polly policy: {Method} {Uri}",
                    request.Method, request.RequestUri);

                // Execute request through Polly policy
                var response = await _policy.ExecuteAsync(
                    ct => base.SendAsync(request, ct),
                    cancellationToken);

                return response;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Polly policy execution failed for {Method} {Uri}",
                    request.Method, request.RequestUri);
                throw;
            }
        }
    }
}
