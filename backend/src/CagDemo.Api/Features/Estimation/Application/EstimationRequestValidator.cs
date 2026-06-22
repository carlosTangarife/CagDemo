using CagDemo.Features.Estimation.Domain;
using FluentValidation;

namespace CagDemo.Features.Estimation.Application;

public class EstimationRequestValidator : AbstractValidator<EstimationRequest>
{
    public EstimationRequestValidator()
    {
        RuleFor(x => x.Description)
            .NotEmpty()
            .MinimumLength(EstimationDefaults.MinDescriptionLength)
            .WithMessage($"description must be at least {EstimationDefaults.MinDescriptionLength} characters")
            .MaximumLength(EstimationDefaults.MaxDescriptionLength)
            .WithMessage($"description must not exceed {EstimationDefaults.MaxDescriptionLength} characters");

        RuleFor(x => x.ProjectType).IsInEnum();
        RuleFor(x => x.DetailLevel).IsInEnum();
        RuleFor(x => x.OutputFormat).IsInEnum();
    }
}
