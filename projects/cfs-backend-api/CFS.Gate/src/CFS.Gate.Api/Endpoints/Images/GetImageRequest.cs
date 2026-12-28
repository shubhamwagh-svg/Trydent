using CFS.Gate.Api.Endpoints.Common;

namespace CFS.Gate.Api.Endpoints.Images; 
public sealed class GetImageRequest:TenantScopedRequest
{
    public string VisitId{get;set;}=null!;
    public Guid ImageId{get;set;}
}
