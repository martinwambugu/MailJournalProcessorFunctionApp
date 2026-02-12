using Azure.Monitor.OpenTelemetry.Exporter;
using MailJournalProcessorFunctionApp.Infrastructure;
using MailJournalProcessorFunctionApp.Infrastructure.Resilience;
using MailJournalProcessorFunctionApp.Interfaces;
using MailJournalProcessorFunctionApp.Middleware;
using MailJournalProcessorFunctionApp.Models;
using MailJournalProcessorFunctionApp.Services;
using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.Azure.Functions.Worker.Extensions.OpenApi.Extensions;
using Microsoft.Azure.WebJobs.Extensions.OpenApi.Core.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using System;
using System.IO;
using System.Linq;

// =====================================================  
// 🔧 CONFIGURATION LOADING  
// =====================================================  

var configuration = new ConfigurationBuilder()
    .SetBasePath(Directory.GetCurrentDirectory())
    .AddJsonFile("local.settings.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables()
    .Build();

string telemetryBackend = configuration["TELEMETRY_BACKEND"]?.ToLowerInvariant() ?? "azure";

// =====================================================  
// 🏗️ HOST BUILDER  
// =====================================================  

var host = new HostBuilder()
    .ConfigureFunctionsWebApplication((context, builder) =>
    {
        // =====================================================  
        // 🌐 CORS CONFIGURATION  
        // =====================================================  

        builder.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
            {
                policy
                    .AllowAnyOrigin()   // ⚠️ Restrict in production to specific origins  
                    .AllowAnyMethod()
                    .AllowAnyHeader();
            });
        });

        // =====================================================  
        // 📊 OPENTELEMETRY: LOGGING PIPELINE  
        // =====================================================  

        builder.Services.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddConsole();
            logging.AddOpenTelemetry(options =>
            {
                options.IncludeScopes = true;
                options.ParseStateValues = true;
                options.IncludeFormattedMessage = true;

                if (telemetryBackend == "onprem")
                {
                    options.AddOtlpExporter(otlp =>
                    {
                        otlp.Endpoint = new Uri(configuration["OTLP_ENDPOINT"] ?? "http://localhost:4317");
                    });
                }
                else if (telemetryBackend == "azure")
                {
                    options.AddAzureMonitorLogExporter(o =>
                    {
                        o.ConnectionString = configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];
                    });
                }
            });
        });

        // =====================================================  
        // 📈 OPENTELEMETRY: METRICS & TRACING  
        // =====================================================  

        var otel = builder.Services.AddOpenTelemetry();

        otel.WithMetrics(metrics =>
        {
            metrics
                .AddRuntimeInstrumentation()
                .AddHttpClientInstrumentation()
                .AddAspNetCoreInstrumentation();

            if (telemetryBackend == "onprem")
            {
                metrics.AddPrometheusHttpListener(options =>
                {
                    options.UriPrefixes = new[] { "http://+:9464/" };
                });
            }
            else if (telemetryBackend == "azure")
            {
                metrics.AddAzureMonitorMetricExporter(o =>
                {
                    o.ConnectionString = configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];
                });
            }
        });

        otel.WithTracing(traces =>
        {
            traces
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .SetSampler(new AlwaysOnSampler());

            if (telemetryBackend == "onprem")
            {
                traces.AddOtlpExporter(otlp =>
                {
                    otlp.Endpoint = new Uri(configuration["OTLP_ENDPOINT"] ?? "http://localhost:4317");
                });
            }
            else if (telemetryBackend == "azure")
            {
                traces.AddAzureMonitorTraceExporter(o =>
                {
                    o.ConnectionString = configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];
                });
            }
        });

        // =====================================================  
        // 🎯 TELEMETRY ABSTRACTION (ICustomTelemetry)  
        // =====================================================  

        if (telemetryBackend == "azure")
        {
            builder.Services.AddApplicationInsightsTelemetryWorkerService();
            builder.Services.AddSingleton<ICustomTelemetry, AzureAppInsightsTelemetry>();
        }
        else
        {
            builder.Services.AddSingleton<ICustomTelemetry, NoOpTelemetry>();
        }


        // =====================================================  
        // 📦 INFRASTRUCTURE: AppConfig  
        // =====================================================  

        var appConfig = new AppConfig();
        context.Configuration.Bind(appConfig);
        // Azure AD values are under "AzureAd" section in Kubernetes (AzureAd__TenantId, etc.)
        context.Configuration.GetSection("AzureAd").Bind(appConfig);
        builder.Services.AddSingleton(appConfig);

        // =====================================================  
        // 🏭 FACTORY PATTERN: Queue & Storage Providers  
        // =====================================================  

        builder.Services.AddSingleton<QueueProviderFactory>();

        // 📌 Register Queue Provider (resolved via factory)  
        builder.Services.AddSingleton<IQueueService>(sp =>
        {
            var factory = sp.GetRequiredService<QueueProviderFactory>();
            return factory.CreateQueueService();
        });

        

        // =====================================================
        // 🔗 DOMAIN SERVICES
        // =====================================================

        // Polly resilience policies for Graph API
        builder.Services.AddSingleton<GraphApiResiliencePolicies>();
        builder.Services.AddTransient<PollyResilienceHandler>();

        // Configure HttpClient for GraphEmailService with Polly handler and timeout
        builder.Services.AddHttpClient<IGraphEmailService, GraphEmailService>()
            .ConfigureHttpClient(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30); // 30-second timeout per request
            })
            .AddHttpMessageHandler<PollyResilienceHandler>();

        builder.Services.AddScoped<IDbConnectionFactory, DbConnectionFactory>();
        builder.Services.AddScoped<IEmailRepository, EmailRepository>();
        builder.Services.AddSingleton<IErrorClassifier, ErrorClassifier>();


        // =====================================================  
        // 📡 APPLICATION INSIGHTS TELEMETRY (Legacy Support)  
        // =====================================================  

        builder.Services.AddSingleton<TelemetryClient>();
        builder.Services.AddSingleton<ITelemetryInitializer, OperationCorrelationTelemetryInitializer>();

        // =====================================================  
        // 🛠️ MIDDLEWARE PIPELINE  
        // =====================================================  


        builder.UseMiddleware<FunctionExceptionMiddleware>();
        builder.UseMiddleware<CorrelationIdMiddleware>();
        builder.UseMiddleware<OperationNameMiddleware>();

        // =====================================================  
        // 📜 OPENAPI / SWAGGER  
        // =====================================================  

        builder.Services.AddSingleton<IOpenApiConfigurationOptions, OpenApiConfig>();
    })
    .ConfigureAppConfiguration(config =>
    {
        config
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("local.settings.json", optional: true, reloadOnChange: true)
            .AddEnvironmentVariables();
    })
    .ConfigureServices(services =>
    {
        // Additional global services (if needed)  
        services.AddCors();
        services.AddHttpClient();
    })
    .ConfigureOpenApi()
    .Build();

// =====================================================  
// 🚀 RUN HOST  
// =====================================================  

host.Run();