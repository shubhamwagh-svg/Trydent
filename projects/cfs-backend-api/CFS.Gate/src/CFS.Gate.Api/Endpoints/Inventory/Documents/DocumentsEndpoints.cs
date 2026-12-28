using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Inventory.Commands;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using FastEndpoints;
using MediatR;
using Microsoft.AspNetCore.Http;

namespace CFS.Gate.Api.Endpoints.Inventory.Documents;

public sealed class GetDocumentsRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
}

public sealed class GetDocumentsEndpoint(ISender sender) : Endpoint<GetDocumentsRequest, IReadOnlyList<ContainerDocumentDto>>
{
    public override void Configure()
    {
        Get("inventory/containers/{containerNo}/documents");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "List container documents";
            s.Description = "Returns all attached documents (BOE, Gate Pass, Invoice, Checklist, Release Order) for the container.";
        });
    }

    public override async Task HandleAsync(GetDocumentsRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetContainerDocumentsQuery(request.ContainerNo), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class UploadDocumentRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
    public string Type { get; set; } = null!;
    public IFormFile File { get; set; } = null!;
}

public sealed class UploadDocumentEndpoint(ISender sender) : Endpoint<UploadDocumentRequest, ContainerDocumentDto>
{
    public override void Configure()
    {
        Post("inventory/containers/{containerNo}/documents");
        AllowFileUploads();
        AuthSchemes("Bearer");
        Policies("yard-inventory.manage|inventory.write");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Upload container document";
            s.Description = "Uploads a document (PDF or image up to 10 MB) attached to the specified container.";
        });
    }

    public override async Task HandleAsync(UploadDocumentRequest request, CancellationToken ct)
    {
        if (request.File == null || request.File.Length == 0)
            throw new BadRequestException("File is required.");

        if (request.File.Length > 10L * 1024 * 1024)
            throw new PayloadTooLargeException("Document file cannot exceed 10 MB.");

        using var memoryStream = new MemoryStream();
        await request.File.CopyToAsync(memoryStream, ct);
        var fileBytes = memoryStream.ToArray();

        var cmd = new UploadContainerDocumentCommand(
            request.ContainerNo,
            request.Type,
            request.File.FileName,
            request.File.ContentType,
            request.File.Length,
            fileBytes);

        var result = await sender.Send(cmd, ct);
        await Send.CreatedAtAsync<GetDocumentsEndpoint>(new { containerNo = request.ContainerNo }, result, cancellation: ct);
    }
}

public sealed class GetDocumentFileRequest : TenantScopedRequest
{
    public Guid DocumentId { get; set; }
}

public sealed class GetDocumentFileEndpoint(ISender sender) : Endpoint<GetDocumentFileRequest>
{
    public override void Configure()
    {
        Get("inventory/documents/{documentId}/file");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Preview or download container document file";
            s.Description = "Streams the private document file with appropriate Content-Type for inline browser preview or download.";
        });
    }

    public override async Task HandleAsync(GetDocumentFileRequest request, CancellationToken ct)
    {
        var doc = await sender.Send(new GetContainerDocumentFileQuery(request.DocumentId), ct);
        await Send.BytesAsync(doc.Data, doc.FileName, doc.ContentType, cancellation: ct);
    }
}

public sealed class DeleteDocumentRequest : TenantScopedRequest
{
    public Guid DocumentId { get; set; }
}

public sealed class DeleteDocumentEndpoint(ISender sender) : Endpoint<DeleteDocumentRequest>
{
    public override void Configure()
    {
        Delete("inventory/documents/{documentId}");
        AuthSchemes("Bearer");
        Policies("yard-inventory.manage|inventory.write");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Delete a container document";
            s.Description = "Removes a document from the container record and logs an audit trail entry.";
        });
    }

    public override async Task HandleAsync(DeleteDocumentRequest request, CancellationToken ct)
    {
        await sender.Send(new DeleteContainerDocumentCommand(request.DocumentId), ct);
        await Send.NoContentAsync(ct);
    }
}
