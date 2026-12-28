using NJsonSchema;
using NSwag;
using NSwag.Generation.Processors;
using NSwag.Generation.Processors.Contexts;

namespace CFS.YardOps.Api.Swagger;

public sealed class SignalRDocumentProcessor : IDocumentProcessor
{
    private const string NegotiatePath =
        "/api/tasks/hub/negotiate";

    private const string OperationId =
        "signalr-task-negotiate";

    public void Process(DocumentProcessorContext context)
    {
        var document = context.Document;

        // Create the path only if it does not exist.
        if (!document.Paths.TryGetValue(
                NegotiatePath, out var pathItem))
        {
            pathItem = new OpenApiPathItem();

            document.Paths.Add(
                NegotiatePath,
                pathItem);
        }

        // Avoid duplicate operation registration.
        if (pathItem.ContainsKey("post"))
        {
            pathItem["post"].OperationId = OperationId;
            return;
        }

        var operation = new OpenApiOperation
        {
            OperationId = OperationId,

            Summary = "SignalR Task Negotiation",

            Description =
                "Establishes an authenticated Azure SignalR " +
                "connection for real-time YardOps task notifications. " +
                "Valid clientId and siteId are required."
        };

        operation.Tags.Add("SignalR");

        // Query parameters
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "negotiateVersion",
            Kind = OpenApiParameterKind.Query,
            IsRequired = false,
            Description = "SignalR negotiation protocol version.",
            Schema = new JsonSchema
            {
                Type = JsonObjectType.Integer,
                Format = "int32"
            }
        });

        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "clientId",
            Kind = OpenApiParameterKind.Query,
            IsRequired = false,
            Description = "Authorized client ID. Required by backend.",
            Schema = new JsonSchema
            {
                Type = JsonObjectType.String,
                Format = "uuid"
            }
        });

        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "siteId",
            Kind = OpenApiParameterKind.Query,
            IsRequired = false,
            Description = "Authorized site ID. Required by backend.",
            Schema = new JsonSchema
            {
                Type = JsonObjectType.String,
                Format = "uuid"
            }
        });

        // Reuse existing JWT security definition.
        if (document.SecurityDefinitions.ContainsKey(
                "JWTBearerAuth"))
        {
            operation.Security =
                new List<OpenApiSecurityRequirement>
                {
                    new()
                    {
                        {
                            "JWTBearerAuth",
                            Array.Empty<string>()
                        }
                    }
                };
        }

        // Expected responses
        operation.Responses.Add("200", new OpenApiResponse
        {
            Description =
                "Negotiation successful. Returns Azure SignalR " +
                "connection URL and temporary access token."
        });

        operation.Responses.Add("400", new OpenApiResponse
        {
            Description = "Invalid client or site scope."
        });

        operation.Responses.Add("401", new OpenApiResponse
        {
            Description = "Unauthorized or expired JWT."
        });

        operation.Responses.Add("403", new OpenApiResponse
        {
            Description = "Insufficient permission or tenant access."
        });

        operation.Responses.Add("500", new OpenApiResponse
        {
            Description = "Internal server error."
        });

        operation.Responses.Add("503", new OpenApiResponse
        {
            Description = "SignalR service unavailable."
        });

        // Include operation in generated Swagger.
        pathItem.Add("post", operation);
    }
}
