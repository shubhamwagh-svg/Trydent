using CFS.Integration.Application.Webhooks;

namespace CFS.Integration.Test.Webhooks;

public sealed class WebhookRetryPolicyTests
{
    [Theory]
    [InlineData(200)]
    [InlineData(202)]
    [InlineData(204)]
    public void Success_codes_are_recognized(int code) => Assert.True(WebhookRetryPolicy.IsSuccess(code));

    [Theory]
    [InlineData(408)]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(503)]
    public void Transient_codes_are_retryable(int code) => Assert.True(WebhookRetryPolicy.IsRetryable(code));

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    public void Contract_or_auth_errors_are_permanent(int code) => Assert.True(WebhookRetryPolicy.IsPermanentFailure(code));
}
