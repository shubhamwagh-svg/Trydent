using CFS.Admin.Application.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CFS.Admin.Api;

public sealed class ApplicationExceptionHandler(ILogger<ApplicationExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is AccountLockedException locked)
        {
            httpContext.Response.StatusCode = StatusCodes.Status423Locked;
            await httpContext.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = StatusCodes.Status423Locked,
                Title = "Account locked",
                Detail = locked.Message,
                Instance = httpContext.Request.Path
            }, cancellationToken);
            return true;
        }

        if (exception is ApplicationValidationException validation)
        {
            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            await httpContext.Response.WriteAsJsonAsync(new ValidationProblemDetails(validation.Errors.ToDictionary(x => x.Key, x => x.Value))
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Validation failed",
                Instance = httpContext.Request.Path
            }, cancellationToken);
            return true;
        }

        logger.LogError(exception, "Unhandled exception. TraceIdentifier: {TraceIdentifier}", httpContext.TraceIdentifier);

        var message = exception.InnerException is not null
            ? $"{exception.Message} (Inner: {exception.InnerException.Message})"
            : exception.Message;

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "An error occurred while processing your request.",
            Detail = message,
            Instance = httpContext.Request.Path
        }, cancellationToken);
        return true;
    }
}
