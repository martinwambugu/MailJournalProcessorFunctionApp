using MailJournalProcessorFunctionApp.Infrastructure;
using MailJournalProcessorFunctionApp.Interfaces;
using MailJournalProcessorFunctionApp.Middleware;
using MailJournalProcessorFunctionApp.Services;
using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.IO;

var builder = FunctionsApplication.CreateBuilder(args);

// Configuration  
builder.Configuration
    .SetBasePath(Directory.GetCurrentDirectory())
    .AddJsonFile("local.settings.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

// Service registration  
builder.Services.AddScoped<IDbConnectionFactory, DbConnectionFactory>();
builder.Services.AddScoped<ICustomTelemetry, AzureAppInsightsTelemetry>();
builder.Services.AddScoped<IEmailRepository, EmailRepository>();
builder.Services.AddScoped<IGraphEmailService, GraphEmailService>();
builder.Services.AddScoped<IQueueService, QueueService>();

// Telemetry  
builder.Services.AddSingleton<TelemetryClient>();
builder.Services.AddSingleton<ITelemetryInitializer, OperationCorrelationTelemetryInitializer>();

// Middleware - Register services  
builder.Services.AddCustomMiddlewares(builder.Configuration);

// Logging  
builder.Services.AddLogging(lb =>
{
    lb.AddConsole();
    lb.AddApplicationInsights();
});

// ✅ CORRECT: Configure middleware using UseMiddleware directly on builder  
builder.UseMiddleware<FunctionExceptionMiddleware>();
builder.UseMiddleware<CorrelationIdMiddleware>();
builder.UseMiddleware<OperationNameMiddleware>();

// Auth mode switch  
var authMode = builder.Configuration["Auth:Mode"]?.ToLowerInvariant();
if (authMode == "apikey")
{
    builder.UseMiddleware<ApiKeyAuthMiddleware>();
}
else if (authMode == "azuread")
{
    builder.UseMiddleware<AzureAdAuthMiddleware>();
}

builder.Build().Run();