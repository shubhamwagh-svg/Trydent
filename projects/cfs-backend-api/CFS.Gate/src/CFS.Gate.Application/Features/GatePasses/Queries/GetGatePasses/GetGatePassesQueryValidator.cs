using FluentValidation;

namespace CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;

public sealed class GetGatePassesQueryValidator : AbstractValidator<GetGatePassesQuery>
{
    public GetGatePassesQueryValidator()
    {
        RuleFor(x => x.Criteria.Page)
            .GreaterThan(0)
            .WithMessage("Page must be greater than 0.");

        RuleFor(x => x.Criteria.PageSize)
            .InclusiveBetween(1, 100)
            .WithMessage("PageSize must be between 1 and 100.");
    }
}
