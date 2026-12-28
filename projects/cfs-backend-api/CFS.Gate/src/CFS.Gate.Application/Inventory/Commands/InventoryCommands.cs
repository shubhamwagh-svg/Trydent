using CFS.Gate.Application.Inventory.Models;
using MediatR;

namespace CFS.Gate.Application.Inventory.Commands;

public sealed record MoveContainerCommand(
    string ContainerNo,
    MoveContainerRequestDto Request) : IRequest<ContainerMoveResultDto>;

public sealed record CreateContainerHoldCommand(
    string ContainerNo,
    CreateHoldRequestDto Request) : IRequest<ContainerHoldDto>;

public sealed record ReleaseContainerHoldCommand(
    string HoldIdOrRef,
    ReleaseHoldRequestDto? Request = null) : IRequest<ContainerHoldDto>
{
    public ReleaseContainerHoldCommand(Guid holdId)
        : this(holdId.ToString(), null)
    {
    }
}

public sealed record UploadContainerDocumentCommand(
    string ContainerNo,
    string Type,
    string FileName,
    string ContentType,
    long SizeBytes,
    byte[] FileBytes) : IRequest<ContainerDocumentDto>;

public sealed record DeleteContainerDocumentCommand(
    Guid DocumentId) : IRequest<bool>;

public sealed record AddContainerCommand(
    AddContainerRequestDto Request) : IRequest<InventoryContainerDto>;

public sealed record BulkAddContainersCommand(
    BulkAddContainersRequestDto Request) : IRequest<BulkAddContainersResponseDto>;

public sealed record EditContainerCommand(
    string CurrentContainerNo,
    EditContainerRequestDto Request) : IRequest<InventoryContainerDto>;

public sealed record StarContainerCommand(
    string ContainerNo,
    bool Starred) : IRequest<bool>;

public sealed record CreateSavedFilterCommand(
    CreateSavedFilterRequestDto Request) : IRequest<SavedFilterDto>;

public sealed record DeleteSavedFilterCommand(
    Guid FilterId) : IRequest<bool>;

public sealed record UpsertContainerCustomsCommand(
    string ContainerNo,
    UpsertCustomsRequestDto Request) : IRequest<ContainerCustomsDto>;


