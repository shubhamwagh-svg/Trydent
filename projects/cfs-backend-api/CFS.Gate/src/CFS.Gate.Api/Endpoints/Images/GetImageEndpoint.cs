using CFS.Gate.Application.Images.Query;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Images;
public sealed class GetImageEndpoint(ISender sender):Endpoint<GetImageRequest>
{
    public override void Configure()
    {
        Get("gate/visits/{VisitId}/images/{ImageId}");AuthSchemes("Bearer");Policies("gate-events.view|gate.images.read");Tags("Images");
    }
    public override async Task HandleAsync(GetImageRequest request,CancellationToken ct)
    {
        var item=await sender.Send(new GetImageQuery(request.VisitId,request.ImageId),ct);
        if(item is null){await Send.NotFoundAsync(ct);return;}var etag=$"\"{Convert.ToHexString(item.Sha256)}\"";
        if(HttpContext.Request.Headers["If-None-Match"].Any(x=>string.Equals(x,etag,StringComparison.Ordinal))){HttpContext.Response.StatusCode=StatusCodes.Status304NotModified;return;}HttpContext.Response.Headers.ETag=etag;HttpContext.Response.Headers.CacheControl="private, max-age=86400";if(!string.IsNullOrWhiteSpace(item.ImageUrl)){HttpContext.Response.Redirect(item.ImageUrl,permanent:false);return;}
        if(item.LegacyData is not null){HttpContext.Response.ContentType=item.ContentType;await HttpContext.Response.Body.WriteAsync(item.LegacyData,ct);return;}await Send.NotFoundAsync(ct);
    }
}
