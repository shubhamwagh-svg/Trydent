namespace CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;

public sealed record GatePassSearchCriteria(
    int Page = 1,
    int PageSize = 10,
    string? Search = null,
    string? ContainerNumber = null,
    string? GatePassNumber = null,
    string? GateType = null,
    string? Status = null,
    string? ContainerType = null,
    string? MovementCategory = null,
    string? SpecialHandling = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? Sort = "created_desc");
