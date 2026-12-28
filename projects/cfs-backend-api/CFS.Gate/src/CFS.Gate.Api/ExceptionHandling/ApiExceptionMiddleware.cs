using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Domain.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace CFS.Gate.Api.ExceptionHandling;

public sealed class ApiExceptionMiddleware(ILogger<ApiExceptionMiddleware> log) : IMiddleware
{
    public async Task InvokeAsync(HttpContext ctx, RequestDelegate next)
    {
        try
        {
            await next(ctx);
        }
        catch (InventoryApiException iex)
        {
            log.LogWarning(
                "Inventory request rejected with status {Status}: {Message}. TraceId {TraceId}",
                iex.StatusCode,
                iex.Message,
                ctx.TraceIdentifier);

            if (ctx.Response.HasStarted)
                throw;

            ctx.Response.StatusCode = iex.StatusCode;
            ctx.Response.ContentType = "application/json";

            if (iex.Errors is { Count: > 0 })
            {
                await ctx.Response.WriteAsJsonAsync(new
                {
                    message = iex.Message,
                    errors = iex.Errors
                });
            }
            else
            {
                await ctx.Response.WriteAsJsonAsync(new
                {
                    message = iex.Message
                });
            }
        }
        catch (Exception ex)
        {
            var (status, title) = ex switch
            {
                ValidationException => (StatusCodes.Status400BadRequest, "Validation failed"),
                BadRequestException => (StatusCodes.Status400BadRequest, "Bad request"),
                BadHttpRequestException bre when bre.StatusCode == StatusCodes.Status413PayloadTooLarge => (StatusCodes.Status413PayloadTooLarge, "Payload too large"),
                UnauthorizedException => (StatusCodes.Status401Unauthorized, "Unauthorized"),
                ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden"),
                NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
                ConflictException => (StatusCodes.Status409Conflict, "Conflict"),
                PersistenceConflictException => (StatusCodes.Status409Conflict, "Conflict"),
                DomainRuleException => (StatusCodes.Status409Conflict, "Conflict"),
                PayloadTooLargeException => (StatusCodes.Status413PayloadTooLarge, "Payload too large"),
                InvalidImageException => (StatusCodes.Status422UnprocessableEntity, "Invalid image"),
                StorageUnavailableException => (StatusCodes.Status503ServiceUnavailable, "Storage unavailable"),
                _ => (StatusCodes.Status500InternalServerError, "Unexpected server error")
            };

            if (status >= 500)
            {
                log.LogError(ex, "Unhandled request failure. TraceId {TraceId}", ctx.TraceIdentifier);
            }
            else
            {
                log.LogWarning(
                    "Request rejected with status {Status}: {Message}. TraceId {TraceId}",
                    status,
                    ex.Message,
                    ctx.TraceIdentifier);
            }

            if (ctx.Response.HasStarted)
                throw;

            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/problem+json";

            if (status == StatusCodes.Status401Unauthorized)
                ctx.Response.Headers.WWWAuthenticate = "Bearer";

            var problem = new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = ex.Message,
                Instance = ctx.Request.Path
            };

            problem.Extensions["traceId"] = ctx.TraceIdentifier;
            problem.Extensions["exceptionType"] = ex.GetType().Name;
            if (ex.InnerException is not null)
            {
                problem.Extensions["innerException"] = ex.InnerException.Message;
            }

            if (ex is ValidationException validationException)
            {
                problem.Extensions["errors"] = validationException.Errors
                    .GroupBy(x => x.PropertyName)
                    .ToDictionary(
                        group => group.Key,
                        group => group
                            .Select(x => x.ErrorMessage)
                            .Distinct()
                            .ToArray());
            }

            await ctx.Response.WriteAsJsonAsync(problem);
        }
    }
}
