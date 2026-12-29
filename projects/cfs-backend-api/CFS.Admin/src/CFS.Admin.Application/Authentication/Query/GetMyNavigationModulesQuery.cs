using System.Collections.Generic;
using Ardalis.Result;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed record GetMyNavigationModulesQuery : IRequest<Result<IReadOnlyList<NavigationModuleDto>>>;
