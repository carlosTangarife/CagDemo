using CagDemo.Features.Estimation.Domain;
using FluentValidation;

namespace CagDemo.Features.Estimation.Application;

public class PhaseValidator : AbstractValidator<Phase>
{
    public PhaseValidator()
    {
        RuleFor(x => x.Name).NotEmpty();
        RuleFor(x => x.DurationWeeks).InclusiveBetween(1, 52);
        RuleFor(x => x.CostEur).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ConfidencePct).InclusiveBetween(0, 100);
    }
}

public class EstimationResultValidator : AbstractValidator<EstimationResult>
{
    public EstimationResultValidator()
    {
        RuleFor(x => x.Summary).NotEmpty();
        RuleFor(x => x.TotalDurationWeeks).GreaterThanOrEqualTo(1);
        RuleFor(x => x.TotalCostEur).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ConfidencePct).InclusiveBetween(0, 100);
        RuleFor(x => x.Phases).NotEmpty();
        RuleForEach(x => x.Phases).SetValidator(new PhaseValidator());

        RuleFor(x => x)
            .Must(WeeksMatchPhases)
            .WithMessage("total_duration_weeks does not match the sum of phases");

        RuleFor(x => x)
            .Must(CostMatchesPhases)
            .WithMessage("total_cost_eur does not match the sum of phases");
    }

    private static bool WeeksMatchPhases(EstimationResult r) =>
        Math.Abs(r.Phases.Sum(p => p.DurationWeeks) - r.TotalDurationWeeks) <= 1;

    private static bool CostMatchesPhases(EstimationResult r)
    {
        if (r.TotalCostEur == 0) { return r.Phases.Sum(p => p.CostEur) == 0; }
        var sum = r.Phases.Sum(p => p.CostEur);
        return Math.Abs(sum - r.TotalCostEur) / (double)r.TotalCostEur <= 0.05;
    }
}
