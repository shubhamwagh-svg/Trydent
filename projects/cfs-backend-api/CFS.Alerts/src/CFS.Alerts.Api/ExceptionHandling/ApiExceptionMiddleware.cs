using CFS.Alerts.Application.Common;
using FluentValidation;

namespace CFS.Alerts.Api.ExceptionHandling;

public sealed class ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> log)
{
    public async Task Invoke(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (ValidationException vex)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(new
            {
                type = "https://httpstatuses.com/400",
                title = "Validation failed",
                status = 400,
                detail = string.Join("; ", vex.Errors.Select(e => e.ErrorMessage)),
                errors = vex.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()),
                traceId = context.TraceIdentifier
            });
        }
        catch (Exception ex)
        {
            var (statusCode, title) = ex switch
            {
                BadRequestException => (400, "Bad request"),
                System.Text.Json.JsonException => (400, "Bad request"),
                KeyNotFoundException => (400, "Unknown alert code"),
                NotFoundException => (404, "Not found"),
                ConflictException => (409, "Conflict"),
                ForbiddenException => (403, "Forbidden"),
                _ => (500, "Internal server error")
            };

            if (statusCode == 500)
            {
                log.LogError(ex, "Unhandled CFS.Alerts error");
            }

            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(new
            {
                type = $"https://httpstatuses.com/{statusCode}",
                title,
                status = statusCode,
                detail = ex.Message,
                traceId = context.TraceIdentifier
            });
        }
    }
}
