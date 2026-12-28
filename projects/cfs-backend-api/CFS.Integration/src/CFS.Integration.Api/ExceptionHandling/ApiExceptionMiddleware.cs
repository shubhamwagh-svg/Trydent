using CFS.Integration.Application.Common.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace CFS.Integration.Api.ExceptionHandling;

public sealed class ApiExceptionMiddleware(ILogger<ApiExceptionMiddleware> log) : IMiddleware
{
    public async Task InvokeAsync(HttpContext ctx, RequestDelegate next)
    {
        try
        {
            await next(ctx);
        }
        catch (Exception ex)
        {
            var (status, title) = ex switch
            {
                ValidationException => (400, "Validation failed"),
                BadRequestException or System.Text.Json.JsonException or BadHttpRequestException => (400, "Bad request"),
                UnauthorizedException => (401, "Unauthorized"),
                ForbiddenException => (403, "Forbidden"),
                NotFoundException => (404, "Not found"),
                ConflictException => (409, "Conflict"),
                ServiceUnavailableException => (503, "Service unavailable"),
                _ => (500, "Unexpected server error")
            };

            if (status >= 500) log.LogError(ex, "Request failed. TraceId {TraceId}", ctx.TraceIdentifier);
            else log.LogWarning("Request rejected {Status}: {Message}. TraceId {TraceId}", status, ex.Message, ctx.TraceIdentifier);

            if (ctx.Response.HasStarted) throw;

            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/problem+json";
            var problem = new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = status == 500 ? "An unexpected server error occurred." : ex.Message,
                Instance = ctx.Request.Path
            };
            problem.Extensions["traceId"] = ctx.TraceIdentifier;

            if (ex is ValidationException validation)
            {
                problem.Extensions["errors"] = validation.Errors
                    .GroupBy(x => x.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(x => x.ErrorMessage).Distinct().ToArray());
            }

            await ctx.Response.WriteAsJsonAsync(problem);
        }
    }
}
