using CFS.Integration.Infrastructure.Webhooks;

namespace CFS.Integration.Test.Webhooks;

public sealed class WebhookSignerTests
{
    [Fact]
    public void Signature_is_deterministic()
    {
        var a = WebhookSigner.CreateHmacSha256("secret", 12345, "{\"x\":1}");
        var b = WebhookSigner.CreateHmacSha256("secret", 12345, "{\"x\":1}");
        Assert.Equal(a, b);
        Assert.StartsWith("sha256=", a);
    }
}
