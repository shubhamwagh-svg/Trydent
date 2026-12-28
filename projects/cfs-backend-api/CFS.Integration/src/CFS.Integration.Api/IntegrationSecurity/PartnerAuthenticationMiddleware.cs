using System.Security.Cryptography;
using System.Text;
using CFS.Integration.Application.Abstractions.Persistence;

namespace CFS.Integration.Api.IntegrationSecurity;

public sealed class PartnerAuthenticationMiddleware(
    RequestDelegate next,
    ILogger<PartnerAuthenticationMiddleware> logger)
{
    public const string PartnerItemKey = "CFS.Integration.Partner";

    public async Task InvokeAsync(HttpContext context, IIntegrationRepository repository)
    {
        if (!context.Request.Path.StartsWithSegments("/api/v1/integration", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        var partnerCode = context.Request.Headers["X-Partner-Code"].FirstOrDefault();
        var apiKey = context.Request.Headers["X-Integration-Key"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(partnerCode) || string.IsNullOrWhiteSpace(apiKey))
        {
            await Reject(context, StatusCodes.Status401Unauthorized, "X-Partner-Code and X-Integration-Key are required.");
            return;
        }

        var partner = await repository.GetPartnerByCodeAsync(partnerCode, context.RequestAborted);
        if (partner is null)
        {
            logger.LogWarning("Unknown integration partner code {PartnerCode}.", partnerCode);
            await Reject(context, StatusCodes.Status401Unauthorized, "Invalid integration credentials.");
            return;
        }

        var presented = SHA256.HashData(Encoding.UTF8.GetBytes(apiKey));
        byte[] expected;
        try { expected = Convert.FromHexString(partner.ApiKeySha256); }
        catch
        {
            await Reject(context, StatusCodes.Status500InternalServerError, "Partner credential configuration is invalid.");
            return;
        }

        if (presented.Length != expected.Length || !CryptographicOperations.FixedTimeEquals(presented, expected))
        {
            logger.LogWarning("Invalid API key for integration partner {PartnerCode}.", partnerCode);
            await Reject(context, StatusCodes.Status401Unauthorized, "Invalid integration credentials.");
            return;
        }

        context.Items[PartnerItemKey] = partner;
        await next(context);
    }

    private static async Task Reject(HttpContext context, int status, string detail)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(new
        {
            type = "about:blank",
            title = status == 401 ? "Unauthorized" : "Integration authentication error",
            status,
            detail,
            traceId = context.TraceIdentifier
        });
    }
}
