# Kubernetes Configuration Review for MailJournalProcessorFunctionApp

**Date:** 2026-02-12  
**Reviewer:** AI Assistant  
**Purpose:** Verify all configuration variables required by the codebase are present in `mailjournalprocessorfunction.yaml`

---

## Executive Summary

✅ **Most configurations are present**, but there are **critical missing variables** and **naming mismatches** that need to be addressed.

### Critical Issues:
1. ❌ **APPLICATIONINSIGHTS_CONNECTION_STRING** - Missing (required when `TELEMETRY_BACKEND=azure`)
2. ❌ **RabbitMq:VirtualHost** - Missing (used in `EmailProcessorFunction.cs`)
3. ❌ **Queues:EmailProcessing** and **Queues:BlobExport** - Missing (used by queue providers)
4. ⚠️ **RabbitMq:Host** vs **RabbitMq__HostName** - Naming mismatch
5. ⚠️ **RabbitMq:Username** vs **RabbitMq__UserName** - Naming mismatch
6. ⚠️ **AzureServiceBus:ConnectionString** - Missing (required if using Azure Service Bus)

---

## Detailed Configuration Analysis

### 1. ✅ Telemetry Configuration

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `TELEMETRY_BACKEND` | `Program.cs:34` | ✅ Present | Used to select telemetry backend |
| `OTLP_ENDPOINT` | `Program.cs:76,129` | ✅ Present | Used when `TELEMETRY_BACKEND=onprem` |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | `Program.cs:83,113,136` | ❌ **MISSING** | **Required when `TELEMETRY_BACKEND=azure`** |
| `PROMETHEUS_ENABLED` | Not found in code | ✅ Present | May be used by OpenTelemetry SDK |
| `HYBRID_TELEMETRY` | Not found in code | ✅ Present | May be used by OpenTelemetry SDK |

**Action Required:** Add `APPLICATIONINSIGHTS_CONNECTION_STRING` to Secrets if using Azure telemetry backend.

---

### 2. ✅ Azure Functions Runtime

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `FUNCTIONS_WORKER_RUNTIME` | Required by Azure Functions | ✅ Present | Set to `dotnet-isolated` |
| `AzureWebJobsStorage` | `AzureStorageQueueService.cs:137` | ✅ Present (in Secrets) | Used for Azure Storage Queue |

---

### 3. ✅ OpenAPI/Swagger Configuration

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `OpenApi:Title` | `OpenApiConfig.cs:23` | ✅ Present | ✅ |
| `OpenApi:Version` | `OpenApiConfig.cs:24` | ✅ Present | ✅ |
| `OpenApi:Description` | `OpenApiConfig.cs:25` | ✅ Present | ✅ |
| `OpenApi:ContactName` | `OpenApiConfig.cs:26` | ✅ Present | ✅ |
| `OpenApi:ContactEmail` | `OpenApiConfig.cs:27` | ✅ Present | ✅ |
| `OpenApi:HttpRoutePrefix` | Not found in code | ✅ Present | May be used by OpenAPI extension |
| `OpenApi:HideSwaggerUI` | Not found in code | ✅ Present | May be used by OpenAPI extension |
| `OpenApi:HideDocument` | Not found in code | ✅ Present | May be used by OpenAPI extension |
| `OpenApi:ShowAuth` | Not found in code | ✅ Present | May be used by OpenAPI extension |

**Status:** All OpenAPI configurations are present. Some may be used by the OpenAPI extension rather than directly in code.

---

### 4. ✅ Authentication Configuration

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `Auth:Mode` / `Auth__Mode` | `ApiKeyAuthMiddleware.cs:53` | ✅ Present | Supports both `:` and `__` formats |
| `Auth:ApiKey` / `Auth__ApiKey` | `ApiKeyAuthMiddleware.cs:62` | ✅ Present (in Secrets) | Supports both formats |

---

### 5. ✅ Azure AD Configuration

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `AzureAd:TenantId` / `AzureAd__TenantId` | `AzureAdAuthMiddleware.cs:34,84` | ✅ Present (in Secrets) | Supports both formats |
| `AzureAd:ClientId` / `AzureAd__ClientId` | `GraphEmailService.cs:43` | ✅ Present (in Secrets) | Supports both formats |
| `AzureAd:ClientSecret` / `AzureAd__ClientSecret` | `GraphEmailService.cs:44` | ✅ Present (in Secrets) | Supports both formats |
| `AzureAd:Audience` / `AzureAd__Audience` | `AzureAdAuthMiddleware.cs:88` | ✅ Present | ✅ |

---

### 6. ⚠️ Queue Provider Configuration

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `QueueProviderType` | `QueueProviderFactory.cs:33`, `EmailProcessorFunction.cs:84` | ✅ Present | ✅ |
| `Queues:EmailProcessing` | `RabbitMqQueueService.cs:41`, `AzureStorageQueueService.cs:35`, `AzureServiceBusQueueService.cs:44` | ❌ **MISSING** | **Required by all queue providers** |
| `Queues:BlobExport` | `RabbitMqQueueService.cs:42`, `AzureStorageQueueService.cs:36`, `AzureServiceBusQueueService.cs:45` | ❌ **MISSING** | **Required by all queue providers** |

**Action Required:** Add `Queues:EmailProcessing` and `Queues:BlobExport` to ConfigMap.

---

### 7. ⚠️ RabbitMQ Configuration

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `RabbitMq:Host` / `RabbitMq__HostName` | `RabbitMqQueueService.cs:67` uses `RabbitMq:Host`<br>`EmailProcessorFunction.cs:129` uses `RabbitMq:HostName` | ⚠️ **MISMATCH** | Code uses `RabbitMq:Host` in QueueService but `RabbitMq:HostName` in EmailProcessorFunction |
| `RabbitMq:Port` / `RabbitMq__Port` | `RabbitMqQueueService.cs:68`, `EmailProcessorFunction.cs:130` | ✅ Present | ✅ |
| `RabbitMq:Username` / `RabbitMq__UserName` | `RabbitMqQueueService.cs:69` uses `RabbitMq:Username`<br>`EmailProcessorFunction.cs:131` uses `RabbitMq:UserName` | ⚠️ **MISMATCH** | Code uses `RabbitMq:Username` in QueueService but `RabbitMq:UserName` in EmailProcessorFunction |
| `RabbitMq:Password` / `RabbitMq__Password` | `RabbitMqQueueService.cs:70`, `EmailProcessorFunction.cs:132` | ✅ Present (in Secrets) | ✅ |
| `RabbitMq:VirtualHost` / `RabbitMq__VirtualHost` | `EmailProcessorFunction.cs:133` | ❌ **MISSING** | **Required by EmailProcessorFunction** |
| `RabbitMq:QueueName` / `RabbitMq__QueueName` | `EmailProcessorFunction.cs:146` | ✅ Present | ✅ |
| `RabbitMq:ExchangeName` / `RabbitMq__ExchangeName` | Not found in code | ✅ Present | May be used for future features |
| `RabbitMq:RoutingKey` / `RabbitMq__RoutingKey` | Not found in code | ✅ Present | May be used for future features |
| `RabbitMq:Durable` / `RabbitMq__Durable` | Not found in code | ✅ Present | May be used for future features |
| `RabbitMq:ConnectionTimeoutSeconds` | Not found in code | ✅ Present | May be used for future features |
| `RabbitMq:PublishTimeoutSeconds` | Not found in code | ✅ Present | May be used for future features |

**Action Required:**
1. Add `RabbitMq:VirtualHost` to ConfigMap (default: `/`)
2. Standardize naming: Use `RabbitMq:HostName` and `RabbitMq:UserName` consistently (or update code to use `RabbitMq:Host` and `RabbitMq:Username`)

---

### 8. ⚠️ Azure Service Bus Configuration

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `AzureServiceBus:ConnectionString` | `AzureServiceBusQueueService.cs:36` | ❌ **MISSING** | **Required if using Azure Service Bus** |

**Action Required:** Add `AzureServiceBus:ConnectionString` to Secrets if using Azure Service Bus as queue provider.

---

### 9. ✅ Storage Provider Configuration

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `StorageProviderType` | `AppConfig.cs:93` | ✅ Present | ✅ |
| `AzureBlobConnectionString` | `AppConfig.cs:98` | ✅ Present (in Secrets) | ✅ |
| `AzureBlobContainerName` | `AppConfig.cs:103` | ✅ Present | ✅ |
| `MinioEndpoint` | `AppConfig.cs:109` | ✅ Present | ✅ |
| `MinioAccessKey` | `AppConfig.cs:114` | ✅ Present (in Secrets) | ✅ |
| `MinioSecretKey` | `AppConfig.cs:119` | ✅ Present (in Secrets) | ✅ |
| `MinioBucketName` | `AppConfig.cs:124` | ✅ Present | ✅ |
| `MinioUseSSL` | `AppConfig.cs:129` | ✅ Present | ✅ |

---

### 10. ✅ Database Configuration

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `ConnectionStrings:PostgreSqlConnection` / `ConnectionStrings__PostgreSqlConnection` | `DbConnectionFactory.cs:25` | ✅ Present (in Secrets) | ✅ |

---

### 11. ⚠️ Resilience Policy Configuration (Optional)

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `CircuitBreakerFailureThreshold` | `GraphApiResiliencePolicies.cs:112` | ❌ Missing | Has default value: 5 |
| `CircuitBreakerOpenDurationSeconds` | `GraphApiResiliencePolicies.cs:113` | ❌ Missing | Has default value: 30 |
| `RetryMaxAttempts` | `GraphApiResiliencePolicies.cs:73,88` | ❌ Missing | Has default value: 3 |
| `RetryMedianFirstDelayMs` | `GraphApiResiliencePolicies.cs:72` | ❌ Missing | Has default value: 1000 |
| `RateLimitPermits` | `AppConfig.cs:164` | ❌ Missing | Has default value: 100 |
| `RateLimitWindowSeconds` | `AppConfig.cs:170` | ❌ Missing | Has default value: 60 |

**Status:** These have default values in `AppConfig.cs`, so they're optional. Consider adding them to ConfigMap if you need to customize them.

---

### 12. ⚠️ Notification Retry Configuration (Not Found in Code)

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `NotificationRetry__MaxRetryCount` | Not found | ✅ Present | May be used by a different component |
| `NotificationRetry__TimeWindowHours` | Not found | ✅ Present | May be used by a different component |
| `NotificationRetryJob__MaxRetries` | Not found | ✅ Present | May be used by a different component |
| `NotificationRetryJob__BatchSize` | Not found | ✅ Present | May be used by a different component |
| `NotificationRetryJob__Enabled` | Not found | ✅ Present | May be used by a different component |
| `SubscriptionValidation__ExpirationGracePeriodMinutes` | Not found | ✅ Present | May be used by a different component |
| `SubscriptionValidation__AllowExpiredWithinGracePeriod` | Not found | ✅ Present | May be used by a different component |

**Status:** These appear to be for a different component (possibly MailNotificationFunctionApp). They're safe to keep but not required by MailJournalProcessorFunctionApp.

---

### 13. ✅ CORS Configuration

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `WEBSITE_CORS_ALLOWED_ORIGINS` | Used by Azure Functions runtime | ✅ Present | ✅ |

---

### 14. ✅ Logging Configuration

| Variable | Code Usage | YAML Status | Notes |
|----------|------------|-------------|-------|
| `Logging:LogLevel:Default` | Used by .NET logging | ✅ Present | ✅ |
| `Logging:LogLevel:Microsoft` | Used by .NET logging | ✅ Present | ✅ |

---

## Summary of Required Actions

### 🔴 Critical (Must Fix)

1. **Add `APPLICATIONINSIGHTS_CONNECTION_STRING` to Secrets** (if using Azure telemetry backend)
   ```yaml
   APPLICATIONINSIGHTS_CONNECTION_STRING: "InstrumentationKey=...;IngestionEndpoint=..."
   ```

2. **Add `RabbitMq:VirtualHost` to ConfigMap**
   ```yaml
   RabbitMq__VirtualHost: "/"
   ```

3. **Add queue names to ConfigMap**
   ```yaml
   Queues__EmailProcessing: "email-processing-queue"
   Queues__BlobExport: "blob-export-queue"
   ```

4. **Fix RabbitMQ naming inconsistencies:**
   - Code uses `RabbitMq:Host` in `RabbitMqQueueService.cs` but `RabbitMq:HostName` in `EmailProcessorFunction.cs`
   - Code uses `RabbitMq:Username` in `RabbitMqQueueService.cs` but `RabbitMq:UserName` in `EmailProcessorFunction.cs`
   - **Recommendation:** Update `RabbitMqQueueService.cs` to use `RabbitMq:HostName` and `RabbitMq:UserName` to match `EmailProcessorFunction.cs` and the YAML

### 🟡 Important (Should Fix)

5. **Add `AzureServiceBus:ConnectionString` to Secrets** (if using Azure Service Bus)
   ```yaml
   AzureServiceBus__ConnectionString: "Endpoint=sb://..."
   ```

### 🟢 Optional (Nice to Have)

6. **Add resilience policy configurations** (if you want to customize defaults)
   ```yaml
   CircuitBreakerFailureThreshold: "5"
   CircuitBreakerOpenDurationSeconds: "30"
   RetryMaxAttempts: "3"
   RetryMedianFirstDelayMs: "1000"
   RateLimitPermits: "100"
   RateLimitWindowSeconds: "60"
   ```

---

## Recommended YAML Updates

### Add to ConfigMap:

```yaml
# Queue Names (Required)
Queues__EmailProcessing: "email-processing-queue"
Queues__BlobExport: "blob-export-queue"

# RabbitMQ Virtual Host (Required)
RabbitMq__VirtualHost: "/"

# Resilience Policies (Optional - only if customizing defaults)
CircuitBreakerFailureThreshold: "5"
CircuitBreakerOpenDurationSeconds: "30"
RetryMaxAttempts: "3"
RetryMedianFirstDelayMs: "1000"
RateLimitPermits: "100"
RateLimitWindowSeconds: "60"
```

### Add to Secrets:

```yaml
# Application Insights (Required if TELEMETRY_BACKEND=azure)
APPLICATIONINSIGHTS_CONNECTION_STRING: "InstrumentationKey=YOUR_KEY;IngestionEndpoint=https://..."

# Azure Service Bus (Required if QueueProviderType=AzureServiceBus)
AzureServiceBus__ConnectionString: "Endpoint=sb://..."
```

---

## Code Changes Recommended

### Fix RabbitMQ Configuration Naming Consistency

**File:** `MailJournalProcessorFunctionApp/Services/QueueProviders/RabbitMqQueueService.cs`

**Change:**
```csharp
// Line 67: Change from RabbitMq:Host to RabbitMq:HostName
HostName = _configuration["RabbitMq:HostName"] ?? "localhost",

// Line 69: Change from RabbitMq:Username to RabbitMq:UserName  
UserName = _configuration["RabbitMq:UserName"] ?? "guest",
```

This will make the code consistent with `EmailProcessorFunction.cs` and the YAML configuration.

---

## Conclusion

The Kubernetes configuration is **mostly complete**, but **4 critical variables are missing**:
1. `APPLICATIONINSIGHTS_CONNECTION_STRING` (if using Azure telemetry)
2. `RabbitMq:VirtualHost`
3. `Queues:EmailProcessing`
4. `Queues:BlobExport`

Additionally, there are **naming inconsistencies** in the RabbitMQ configuration that should be fixed in the codebase for consistency.

After addressing these issues, the configuration will be fully aligned with the codebase requirements.
