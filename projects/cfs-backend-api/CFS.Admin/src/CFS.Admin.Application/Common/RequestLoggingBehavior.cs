using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.Logging;

namespace CFS.Admin.Application.Common;

public sealed class RequestLoggingBehavior<TRequest, TResponse>(ILogger<RequestLoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var response = await next();
            stopwatch.Stop();
            if (stopwatch.ElapsedMilliseconds > 1000)
                logger.LogWarning("Slow application request {RequestName} completed in {ElapsedMs} ms", requestName, stopwatch.ElapsedMilliseconds);
            else
                logger.LogDebug("Application request {RequestName} completed in {ElapsedMs} ms", requestName, stopwatch.ElapsedMilliseconds);
            return response;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            logger.LogError(ex, "Application request {RequestName} failed after {ElapsedMs} ms", requestName, stopwatch.ElapsedMilliseconds);
            throw;
        }
    }
}
