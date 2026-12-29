using CFS.YardOps.Application.Common;
using FluentValidation;

namespace CFS.YardOps.Api.ExceptionHandling;

public sealed class ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> log)
{
    public async Task Invoke(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (TaskApiException tex)
        {
            context.Response.StatusCode = tex.StatusCode;
            context.Response.ContentType = "application/json";

            if (tex.FieldErrors is { Count: > 0 })
            {
                await context.Response.WriteAsJsonAsync(new
                {
                    code = tex.Code,
                    message = tex.Message,
                    fieldErrors = tex.FieldErrors
                });
            }
            else if (tex.Hold is not null)
            {
                await context.Response.WriteAsJsonAsync(new
                {
                    code = tex.Code,
                    message = tex.Message,
                    hold = tex.Hold
                });
            }
            else
            {
                await context.Response.WriteAsJsonAsync(new
                {
                    code = tex.Code,
                    message = tex.Message
                });
            }
        }
        catch (ZoneApiException zex)
        {
            context.Response.StatusCode = zex.StatusCode;
            context.Response.ContentType = "application/json";

            if (zex.ZoneCount.HasValue)
            {
                await context.Response.WriteAsJsonAsync(new
                {
                    message = zex.Message,
                    zoneCount = zex.ZoneCount.Value
                });
            }
            else if (zex.Errors is { Count: > 0 })
            {
                await context.Response.WriteAsJsonAsync(new
                {
                    message = zex.Message,
                    errors = zex.Errors
                });
            }
            else
            {
                await context.Response.WriteAsJsonAsync(new
                {
                    message = zex.Message
                });
            }
        }
        catch (Exception ex)
        {
            var (statusCode, title) = ex switch
            {
                ValidationException => (400, "Validation failed"),
                BadRequestException => (400, "Bad request"),
                System.Text.Json.JsonException => (400, "Bad request"),
                NotFoundException => (404, "Not found"),
                ConflictException => (409, "Conflict"),
                ForbiddenException => (403, "Forbidden"),
                _ => (500, "Internal server error")
            };

            if (statusCode == 500)
            {
                log.LogError(ex, "Unhandled YardOps error");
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
