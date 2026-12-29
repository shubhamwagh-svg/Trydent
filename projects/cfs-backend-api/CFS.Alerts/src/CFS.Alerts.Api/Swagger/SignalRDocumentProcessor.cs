using NJsonSchema;
using NSwag;
using NSwag.Generation.Processors;
using NSwag.Generation.Processors.Contexts;

namespace CFS.Alerts.Api.Swagger;

public sealed class SignalRDocumentProcessor : IDocumentProcessor
{
    private const string NegotiatePath = "/api/alerts/hub/negotiate";
    private const string OperationId = "signalr-alerts-negotiate";

    public void Process(DocumentProcessorContext context)
    {
        var document = context.Document;
        if (!document.Paths.TryGetValue(NegotiatePath, out var pathItem))
        {
            pathItem = new OpenApiPathItem();
            document.Paths.Add(NegotiatePath, pathItem);
        }

        if (pathItem.ContainsKey("post"))
        {
            pathItem["post"].OperationId = OperationId;
            return;
        }

        var operation = new OpenApiOperation
        {
            OperationId = OperationId,
            Summary = "SignalR Alerts & Device Status Negotiation",
            Description = "Establishes an authenticated SignalR connection for AlertRaised, AlertUpdated, and DeviceStatusChanged live events. Scoped by clientId and siteId; operator tablets may also pass operatorId, equipmentId, or taskId."
        };
        operation.Tags.Add("SignalR");

        AddQueryParam(operation, "negotiateVersion", JsonObjectType.Integer, "int32", "SignalR negotiation protocol version.");
        AddQueryParam(operation, "clientId", JsonObjectType.String, "uuid", "Authorized client ID.");
        AddQueryParam(operation, "siteId", JsonObjectType.String, "uuid", "Authorized site ID.");
        AddQueryParam(operation, "operatorId", JsonObjectType.String, null, "Optional operator tablet filter.");
        AddQueryParam(operation, "equipmentId", JsonObjectType.String, null, "Optional stacker equipment tablet filter.");
        AddQueryParam(operation, "taskId", JsonObjectType.String, null, "Optional task filter.");

        if (document.SecurityDefinitions.ContainsKey("JWTBearerAuth"))
        {
            operation.Security = [new OpenApiSecurityRequirement { { "JWTBearerAuth", Array.Empty<string>() } }];
        }

        operation.Responses.Add("200", new OpenApiResponse { Description = "Negotiation successful." });
        operation.Responses.Add("400", new OpenApiResponse { Description = "Invalid client or site scope." });
        operation.Responses.Add("401", new OpenApiResponse { Description = "Unauthorized or expired JWT." });
        operation.Responses.Add("403", new OpenApiResponse { Description = "Insufficient permission or tenant access." });

        pathItem.Add("post", operation);
    }

    private static void AddQueryParam(OpenApiOperation op, string name, JsonObjectType type, string? format, string description)
    {
        op.Parameters.Add(new OpenApiParameter
        {
            Name = name,
            Kind = OpenApiParameterKind.Query,
            IsRequired = false,
            Description = description,
            Schema = new JsonSchema { Type = type, Format = format }
        });
    }
}
