namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed class ContainerReq
{
    public string ContainerNumber { get; set; } = string.Empty;
    public double ContainerNumberConfidence { get; set; }
    public string Size { get; set; } = string.Empty;
}
