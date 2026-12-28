using CFS.Gate.Application.Inventory.Commands;
using CFS.Gate.Application.Inventory.Queries;
using FluentValidation;

namespace CFS.Gate.Application.Inventory.Validators;

public sealed class GetInventoryContainersValidator : AbstractValidator<GetInventoryContainersQuery>
{
    public GetInventoryContainersValidator()
    {
        RuleFor(x => x.Criteria.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Page must be greater than or equal to 1.");

        RuleFor(x => x.Criteria.PageSize)
            .InclusiveBetween(1, 200)
            .WithMessage("PageSize must be between 1 and 200.");
    }
}

public sealed class MoveContainerValidator : AbstractValidator<MoveContainerCommand>
{
    public MoveContainerValidator()
    {
        RuleFor(x => x.ContainerNo)
            .NotEmpty()
            .WithMessage("Container number is required.");

        RuleFor(x => x.Request.Block)
            .NotEmpty()
            .WithMessage("Block is required.");

        RuleFor(x => x.Request.Row)
            .NotEmpty()
            .WithMessage("Row is required.");

        RuleFor(x => x.Request.Bay)
            .NotEmpty()
            .WithMessage("Bay is required.");

        RuleFor(x => x.Request.Tier)
            .NotEmpty()
            .WithMessage("Tier is required.");
    }
}

public sealed class CreateContainerHoldValidator : AbstractValidator<CreateContainerHoldCommand>
{
    public CreateContainerHoldValidator()
    {
        RuleFor(x => x.ContainerNo)
            .NotEmpty()
            .WithMessage("Container number is required.");

        RuleFor(x => x.Request.Type)
            .NotEmpty()
            .WithMessage("Hold type is required.");

        RuleFor(x => x.Request.Reason)
            .NotEmpty()
            .WithMessage("Hold reason is required.");
    }
}

public sealed class AddContainerValidator : AbstractValidator<AddContainerCommand>
{
    public AddContainerValidator()
    {
        RuleFor(x => x.Request)
            .NotNull()
            .WithMessage("Request body is required.");
    }
}

public sealed class UploadContainerDocumentValidator : AbstractValidator<UploadContainerDocumentCommand>
{
    public UploadContainerDocumentValidator()
    {
        RuleFor(x => x.ContainerNo)
            .NotEmpty()
            .WithMessage("Container number is required.");

        RuleFor(x => x.Type)
            .NotEmpty()
            .WithMessage("Document type is required.");

        RuleFor(x => x.FileName)
            .NotEmpty()
            .WithMessage("File name is required.");

        RuleFor(x => x.SizeBytes)
            .GreaterThan(0)
            .WithMessage("File cannot be empty.")
            .LessThanOrEqualTo(10L * 1024 * 1024)
            .WithMessage("File size cannot exceed 10 MB.");
    }
}

public sealed class CreateSavedFilterValidator : AbstractValidator<CreateSavedFilterCommand>
{
    public CreateSavedFilterValidator()
    {
        RuleFor(x => x.Request.Name)
            .NotEmpty()
            .WithMessage("Saved filter name is required.");
    }
}

