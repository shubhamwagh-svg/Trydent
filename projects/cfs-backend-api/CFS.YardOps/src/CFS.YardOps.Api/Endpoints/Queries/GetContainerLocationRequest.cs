namespace CFS.YardOps.Api.Endpoints.Queries;

public sealed class GetContainerLocationRequest
{
    public string ContainerNumber { get; set; } = string.Empty;
}

// Backward-compatible alias
public sealed class ContainerLocationRequest
{
    public string ContainerNumber { get; set; } = string.Empty;
}
