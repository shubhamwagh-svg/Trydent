using FluentValidation;

namespace CFS.Admin.Application.Sites;

public sealed class UpdateSiteCommandValidator : AbstractValidator<UpdateSiteCommand>
{
    public UpdateSiteCommandValidator()
    {
        RuleFor(x => x.SiteId).NotEmpty();
        RuleFor(x => x.ClientId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.ContactEmail).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.ContactEmail));
        RuleFor(x => x.Latitude).InclusiveBetween(-90, 90).When(x => x.Latitude.HasValue);
        RuleFor(x => x.Longitude).InclusiveBetween(-180, 180).When(x => x.Longitude.HasValue);
        RuleFor(x => x.DefaultContainerCapacity).GreaterThan(0).When(x => x.DefaultContainerCapacity.HasValue);
        RuleFor(x => x.AutoTask)
            .Must(SiteAutoTaskRules.IsValidSetting)
            .WithMessage("AutoTask must be either 'on' or 'off'.")
            .When(x => !string.IsNullOrWhiteSpace(x.AutoTask));
        RuleFor(x => x.AutoTaskUpdatedTime)
            .Must(SiteAutoTaskRules.IsValidTimestamp)
            .WithMessage("AutoTaskUpdatedTime must be a valid ISO-8601 date/time.")
            .When(x => !string.IsNullOrWhiteSpace(x.AutoTaskUpdatedTime));
    }
}
