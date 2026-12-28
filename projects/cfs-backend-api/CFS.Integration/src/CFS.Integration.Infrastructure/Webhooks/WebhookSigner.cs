using System.Security.Cryptography;
using System.Text;

namespace CFS.Integration.Infrastructure.Webhooks;

public static class WebhookSigner
{
    public static string CreateHmacSha256(string secret, long unixTimestamp, string rawBody)
    {
        var material = $"{unixTimestamp}.{rawBody}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(material));
        return $"sha256={Convert.ToHexString(hash).ToLowerInvariant()}";
    }
}
