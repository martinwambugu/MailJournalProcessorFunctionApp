using MailJournalProcessorFunctionApp.Interfaces;
using MailJournalProcessorFunctionApp.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Contrib.WaitAndRetry;
using Polly.Timeout;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace MailJournalProcessorFunctionApp.Infrastructure.Resilience
{
    /// <summary>
    /// Provides Polly resilience policies for Microsoft Graph API calls.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Policies Included:</b>
    /// - Retry with exponential backoff + jitter
    /// - Circuit breaker for cascading failure prevention
    /// - Timeout per request
    /// </para>
    /// </remarks>
    public class GraphApiResiliencePolicies
    {
        private readonly AppConfig _config;
        private readonly ILogger<GraphApiResiliencePolicies> _logger;
        private readonly ICustomTelemetry _telemetry;
        private readonly IAsyncPolicy<HttpResponseMessage> _policy;

        public GraphApiResiliencePolicies(
            IOptions<AppConfig> config,
            ILogger<GraphApiResiliencePolicies> logger,
            ICustomTelemetry telemetry)
        {
            _config = config.Value;
            _logger = logger;
            _telemetry = telemetry;
            _policy = CreatePolicy();
        }

        /// <summary>
        /// Gets the composite resilience policy.
        /// </summary>
        public IAsyncPolicy<HttpResponseMessage> Policy => _policy;

        /// <summary>
        /// Creates the composite resilience policy (retry -> circuit breaker).
        /// </summary>
        /// <remarks>
        /// Note: Timeout is configured at HttpClient level (30 seconds default).
        /// </remarks>
        private IAsyncPolicy<HttpResponseMessage> CreatePolicy()
        {
            var retry = CreateRetryPolicy();
            var circuitBreaker = CreateCircuitBreakerPolicy();

            // Wrap policies: retry -> circuit breaker
            return retry.WrapAsync(circuitBreaker);
        }

        /// <summary>
        /// Creates retry policy with exponential backoff + jitter.
        /// </summary>
        private IAsyncPolicy<HttpResponseMessage> CreateRetryPolicy()
        {
            // Generate exponential backoff delays with jitter
            var delays = Backoff.DecorrelatedJitterBackoffV2(
                medianFirstRetryDelay: TimeSpan.FromMilliseconds(_config.RetryMedianFirstDelayMs),
                retryCount: _config.RetryMaxAttempts);

            return Policy<HttpResponseMessage>
                .Handle<HttpRequestException>()
                .Or<TaskCanceledException>()
                .Or<TimeoutException>()
                .OrResult(response => IsTransientHttpError(response.StatusCode))
                .WaitAndRetryAsync(
                    delays,
                    onRetry: (outcome, delay, retryCount, context) =>
                    {
                        var statusCode = outcome.Result?.StatusCode.ToString() ?? "N/A";
                        var exception = outcome.Exception?.GetType().Name ?? "None";

                        _logger.LogWarning("🔄 Retrying Graph API request (Attempt {AttemptNumber}/{MaxAttempts}). StatusCode={StatusCode}, Exception={Exception}, Delay={Delay}s",
                            retryCount, _config.RetryMaxAttempts, statusCode, exception, delay.TotalSeconds);

                        _telemetry.TrackEvent("GraphApi_Retry", new Dictionary<string, string>
                        {
                            { "AttemptNumber", retryCount.ToString() },
                            { "MaxAttempts", _config.RetryMaxAttempts.ToString() },
                            { "StatusCode", statusCode },
                            { "Exception", exception },
                            { "DelaySeconds", delay.TotalSeconds.ToString("F2") }
                        });
                    });
        }

        /// <summary>
        /// Creates circuit breaker policy.
        /// </summary>
        private IAsyncPolicy<HttpResponseMessage> CreateCircuitBreakerPolicy()
        {
            return Policy<HttpResponseMessage>
                .Handle<HttpRequestException>()
                .OrResult(response => IsCriticalHttpError(response.StatusCode))
                .AdvancedCircuitBreakerAsync(
                    failureThreshold: 0.5, // Open circuit if 50% of requests fail
                    samplingDuration: TimeSpan.FromSeconds(30), // Sample window
                    minimumThroughput: _config.CircuitBreakerFailureThreshold, // Minimum requests before evaluating
                    durationOfBreak: TimeSpan.FromSeconds(_config.CircuitBreakerOpenDurationSeconds),
                    onBreak: (outcome, duration) =>
                    {
                        _logger.LogError("🔴 Circuit breaker OPENED. Graph API calls will be blocked for {Duration} seconds.",
                            duration.TotalSeconds);

                        _telemetry.TrackEvent("GraphApi_CircuitBreaker_Opened", new Dictionary<string, string>
                        {
                            { "BreakDurationSeconds", duration.TotalSeconds.ToString() },
                            { "FailureThreshold", "0.5" },
                            { "MinimumThroughput", _config.CircuitBreakerFailureThreshold.ToString() }
                        });
                    },
                    onReset: () =>
                    {
                        _logger.LogInformation("🟢 Circuit breaker CLOSED. Graph API calls resumed.");

                        _telemetry.TrackEvent("GraphApi_CircuitBreaker_Closed", new Dictionary<string, string>
                        {
                            { "RestoredAt", DateTime.UtcNow.ToString("O") }
                        });
                    },
                    onHalfOpen: () =>
                    {
                        _logger.LogWarning("🟡 Circuit breaker HALF-OPEN. Testing Graph API recovery...");

                        _telemetry.TrackEvent("GraphApi_CircuitBreaker_HalfOpen", new Dictionary<string, string>
                        {
                            { "TestingAt", DateTime.UtcNow.ToString("O") }
                        });
                    });
        }

        /// <summary>
        /// Determines if an HTTP status code represents a transient error (retriable).
        /// </summary>
        private static bool IsTransientHttpError(HttpStatusCode statusCode)
        {
            return statusCode switch
            {
                HttpStatusCode.RequestTimeout => true,        // 408
                HttpStatusCode.TooManyRequests => true,       // 429
                HttpStatusCode.InternalServerError => true,   // 500
                HttpStatusCode.BadGateway => true,            // 502
                HttpStatusCode.ServiceUnavailable => true,    // 503
                HttpStatusCode.GatewayTimeout => true,        // 504
                _ => false
            };
        }

        /// <summary>
        /// Determines if an HTTP status code represents a critical error (circuit breaker trigger).
        /// </summary>
        private static bool IsCriticalHttpError(HttpStatusCode statusCode)
        {
            // Only open circuit for server errors (5xx), not client errors (4xx)
            return (int)statusCode >= 500 && (int)statusCode < 600;
        }
    }
}
