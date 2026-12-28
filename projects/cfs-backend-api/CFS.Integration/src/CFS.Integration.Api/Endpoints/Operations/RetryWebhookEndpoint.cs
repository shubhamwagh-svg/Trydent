using CFS.Integration.Application.Abstractions.Persistence;
using FastEndpoints;

namespace CFS.Integration.Api.Endpoints.Operations;

public sealed class RetryWebhookEndpoint(IIntegrationRepository repository, IUnitOfWork unitOfWork)
    : Endpoint<RetryWebhookRequest>
{
    public override void Configure()
    {
        Post("operations/webhooks/{id}/retry");
        AuthSchemes("Bearer");
        Roles("SystemAdmin", "ClientAdmin");
        Tags("Integration - Operations");
    }

    public override async Task HandleAsync(RetryWebhookRequest req, CancellationToken ct)
    {
        var delivery = await repository.GetWebhookDeliveryAsync(req.Id, ct);
        if (delivery is null)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        delivery.Requeue(DateTimeOffset.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);
        await Send.NoContentAsync(ct);
    }
}
