using CFS.Gate.Application.Images.Dto;
using MediatR;

namespace CFS.Gate.Application.Images.Query;
public sealed record GetImageQuery(string VisitId,Guid ImageId):IRequest<StoredImageDto?>;
