using MediatR;

namespace CFS.Gate.Application.Reference.Query;

public sealed record GetMovementTypesQuery : IRequest<IReadOnlyList<string>>;

public sealed class GetMovementTypesHandler : IRequestHandler<GetMovementTypesQuery, IReadOnlyList<string>>
{
    private static readonly string[] MovementTypes =
    [
        "DROP IMPORT",
        "DROP EXPORT",
        "DROP EMPTY",
        "PICKUP IMPORT",
        "PICKUP EXPORT",
        "PICKUP EMPTY"
    ];

    public Task<IReadOnlyList<string>> Handle(GetMovementTypesQuery request, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>(MovementTypes);
}

public sealed record GetContainerTypesQuery : IRequest<IReadOnlyList<string>>;

public sealed class GetContainerTypesHandler : IRequestHandler<GetContainerTypesQuery, IReadOnlyList<string>>
{
    private static readonly string[] ContainerTypes =
    [
        "DC",
        "HC",
        "RF",
        "OT",
        "FR",
        "TK",
        "PL",
        "VT",
        "IN",
        "BK"
    ];

    public Task<IReadOnlyList<string>> Handle(GetContainerTypesQuery request, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>(ContainerTypes);
}

