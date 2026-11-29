using Farm360.Application.Common.Exceptions;
using Farm360.Domain.Exceptions;
using Microsoft.AspNetCore.Mvc;
using System.Net;
using System.Text.Json;
using ValidationException = Farm360.Application.Common.Exceptions.ValidationException;

namespace Farm360.Api.Middleware;

/// <summary>
/// Global exception handler middleware.
/// Constitution §10 (Exception Standards): All exceptions mapped to RFC 7807 ProblemDetails.
/// Runs FIRST in the pipeline — catches all unhandled exceptions from downstream.
/// NEVER expose internal exception details to the client in production.
/// CorrelationId always included in error response for support tracing.
/// </summary>
public sealed class GlobalExceptionMiddleware(
    RequestDelegate next,
    ILogger<GlobalExceptionMiddleware> logger,
    IHostEnvironment environment)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        var correlationId = context.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString();

        var (statusCode, problemDetails) = exception switch
        {
            // Constitution §9: Validation failures → 422
            ValidationException validationEx => (
                HttpStatusCode.UnprocessableEntity,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/validation",
                    Title = "Validation Failed",
                    Status = (int)HttpStatusCode.UnprocessableEntity,
                    Detail = "One or more validation errors occurred.",
                    Extensions = new Dictionary<string, object?>
                    {
                        ["errors"] = validationEx.Errors,
                        ["correlationId"] = correlationId,
                    },
                }),

            // Constitution §10: Not found → 404
            NotFoundException notFoundEx => (
                HttpStatusCode.NotFound,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/not-found",
                    Title = "Resource Not Found",
                    Status = (int)HttpStatusCode.NotFound,
                    Detail = notFoundEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            KeyNotFoundException keyNotFoundEx => (
                HttpStatusCode.NotFound,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/not-found",
                    Title = "Resource Not Found",
                    Status = (int)HttpStatusCode.NotFound,
                    Detail = keyNotFoundEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Health domain rule violation → 422
            Farm360.Domain.Health.Exceptions.HealthDomainException healthEx => (
                HttpStatusCode.UnprocessableEntity,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/health-rule",
                    Title = "Health Business Rule Violated",
                    Status = (int)HttpStatusCode.UnprocessableEntity,
                    Detail = healthEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Livestock domain rule violation → 422
            Farm360.Domain.Livestock.Exceptions.LivestockDomainException livestockEx => (
                HttpStatusCode.UnprocessableEntity,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/livestock-rule",
                    Title = "Livestock Business Rule Violated",
                    Status = (int)HttpStatusCode.UnprocessableEntity,
                    Detail = livestockEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Feeding domain rule violation → 422
            Farm360.Domain.Feeding.Exceptions.FeedingDomainException feedingEx => (
                HttpStatusCode.UnprocessableEntity,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/feeding-rule",
                    Title = "Feeding Business Rule Violated",
                    Status = (int)HttpStatusCode.UnprocessableEntity,
                    Detail = feedingEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Inventory domain rule violation → 422
            Farm360.Domain.Inventory.Exceptions.InventoryDomainException inventoryEx => (
                HttpStatusCode.UnprocessableEntity,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/inventory-rule",
                    Title = "Inventory Rule Violated",
                    Status = (int)HttpStatusCode.UnprocessableEntity,
                    Detail = inventoryEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Allowed after the user confirms a warning → 422 with the warning's code.
            ConfirmationRequiredException confirmEx => (
                HttpStatusCode.UnprocessableEntity,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/confirmation-required",
                    Title = "Please confirm",
                    Status = (int)HttpStatusCode.UnprocessableEntity,
                    Detail = confirmEx.Message,
                    Extensions = new Dictionary<string, object?>
                    {
                        ["code"] = confirmEx.Code,
                        ["correlationId"] = correlationId,
                    },
                }),

            // Domain rule violation → 422
            DomainException domainEx => (
                HttpStatusCode.UnprocessableEntity,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/domain-rule",
                    Title = "Business Rule Violated",
                    Status = (int)HttpStatusCode.UnprocessableEntity,
                    Detail = domainEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Forbidden → 403
            ForbiddenAccessException forbiddenEx => (
                HttpStatusCode.Forbidden,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/forbidden",
                    Title = "Forbidden",
                    Status = (int)HttpStatusCode.Forbidden,
                    Detail = forbiddenEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Conflict → 409
            ConflictException conflictEx => (
                HttpStatusCode.Conflict,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/conflict",
                    Title = "Conflict",
                    Status = (int)HttpStatusCode.Conflict,
                    Detail = conflictEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Tenant suspended → 402
            TenantSuspendedException tenantEx => (
                HttpStatusCode.PaymentRequired,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/subscription-required",
                    Title = "Subscription Required",
                    Status = (int)HttpStatusCode.PaymentRequired,
                    Detail = tenantEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Account locked → 423
            AccountLockedException lockEx => (
                (HttpStatusCode)423,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/account-locked",
                    Title = "Account Temporarily Locked",
                    Status = 423,
                    Detail = lockEx.Message,
                    Extensions = new Dictionary<string, object?>
                    {
                        ["retryAfter"] = lockEx.LockoutEnd,
                        ["correlationId"] = correlationId,
                    },
                }),

            // Authentication failure → 401
            AuthenticationException authEx => (
                HttpStatusCode.Unauthorized,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/unauthorized",
                    Title = "Unauthorized",
                    Status = (int)HttpStatusCode.Unauthorized,
                    Detail = authEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Unauthorized cross-tenant access → 404 (Security: do not reveal resource existence)
            UnauthorizedAccessException => (
                HttpStatusCode.NotFound,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/not-found",
                    Title = "Resource Not Found",
                    Status = (int)HttpStatusCode.NotFound,
                    Detail = "The requested resource was not found.",
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Cross-tenant write guard (Persistence layer). Details (entity, tenant ids) are logged
            // server-side only; the client gets a generic 403 that never echoes another tenant's id.
            Farm360.Persistence.Interceptors.CrossTenantWriteException => (
                HttpStatusCode.Forbidden,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/forbidden",
                    Title = "Forbidden",
                    Status = (int)HttpStatusCode.Forbidden,
                    Detail = "You are not authorized to perform this action.",
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Argument exception (often thrown by domain guards) → 400
            ArgumentException argEx => (
                HttpStatusCode.BadRequest,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/bad-request",
                    Title = "Bad Request",
                    Status = (int)HttpStatusCode.BadRequest,
                    Detail = argEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Invalid operation (often thrown by domain rules) → 400
            InvalidOperationException invEx => (
                HttpStatusCode.BadRequest,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/bad-request",
                    Title = "Bad Request",
                    Status = (int)HttpStatusCode.BadRequest,
                    Detail = invEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Bad HTTP Request (e.g. JSON binding failure, missing required fields) → 400
            BadHttpRequestException badReqEx => (
                HttpStatusCode.BadRequest,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/bad-request",
                    Title = "Bad Request",
                    Status = (int)HttpStatusCode.BadRequest,
                    Detail = badReqEx.Message,
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Optimistic concurrency (RowVersion) → 409. Must precede DbUpdateException (its base type).
            Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException => (
                HttpStatusCode.Conflict,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/concurrency-conflict",
                    Title = "Concurrent Update",
                    Status = (int)HttpStatusCode.Conflict,
                    Detail = "This record was changed by someone else — reload and try again",
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // Database constraint violation / unique key conflict → 409 Conflict
            Microsoft.EntityFrameworkCore.DbUpdateException dbUpdateEx when dbUpdateEx.InnerException != null &&
                (dbUpdateEx.InnerException.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase) ||
                 dbUpdateEx.InnerException.Message.Contains("unique index", StringComparison.OrdinalIgnoreCase) ||
                 dbUpdateEx.InnerException.Message.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase) ||
                 dbUpdateEx.InnerException.Message.Contains("FOREIGN KEY constraint", StringComparison.OrdinalIgnoreCase)) => (
                HttpStatusCode.Conflict,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/database-conflict",
                    Title = "Database Conflict Error",
                    Status = (int)HttpStatusCode.Conflict,
                    Detail = "A record with the same unique identifier, tag, or key already exists in the system.",
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // General Database update error → 409 Conflict
            Microsoft.EntityFrameworkCore.DbUpdateException dbEx => (
                HttpStatusCode.Conflict,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/database-conflict",
                    Title = "Database Conflict Error",
                    Status = (int)HttpStatusCode.Conflict,
                    Detail = "A database constraint conflict occurred while saving changes.",
                    Extensions = new Dictionary<string, object?> { ["correlationId"] = correlationId },
                }),

            // All other exceptions → 500 (no detail in production)
            _ => (
                HttpStatusCode.InternalServerError,
                new ProblemDetails
                {
                    Type = "https://farm360.ai/errors/server-error",
                    Title = "Server Error",
                    Status = (int)HttpStatusCode.InternalServerError,
                    Detail = environment.IsDevelopment()
                        ? $"{exception.GetType().Name}: {exception.Message}"
                        : "An unexpected error occurred. Please try again later.",
                    Extensions = new Dictionary<string, object?>
                    {
                        ["correlationId"] = correlationId,
                        ["exception"] = environment.IsDevelopment() ? exception.ToString() : null,
                    },
                }),
        };

        // Log with appropriate severity
        if (statusCode == HttpStatusCode.InternalServerError)
        {
            logger.LogError(exception,
                "Unhandled exception [{CorrelationId}] {ExceptionType}: {ExceptionMessage}",
                correlationId, exception.GetType().Name, exception.Message);
        }
        else
        {
            logger.LogWarning(exception,
                "Handled exception [{CorrelationId}] {ExceptionType}: {ExceptionMessage}",
                correlationId, exception.GetType().Name, exception.Message);
        }

        context.Response.StatusCode = (int)statusCode;
        context.Response.ContentType = "application/problem+json";

        Farm360.Api.Localization.ProblemDetailsLocalizer.Localize(problemDetails, context);
        var json = JsonSerializer.Serialize(problemDetails, JsonOptions);
        await context.Response.WriteAsync(json);
    }
}
