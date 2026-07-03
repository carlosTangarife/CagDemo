using CagDemo.Features.Estimation.Domain;

namespace CagDemo.Features.Estimation.Application;

/// <summary>
/// Output guardrail with a <b>filter</b> policy (never throws): a belt-and-suspenders for when the
/// LLM returns an <see cref="EstimationStatus.Estimated"/> result with low confidence WITHOUT
/// self-declaring a decline. Adapted from the reference's <c>enforce_scope_response</c> to our
/// contract: we set the typed <see cref="EstimationStatus.InsufficientInfo"/> (not a string prefix)
/// and produce the empty-phases / zero-totals shape our <c>EstimationResultValidator</c> requires
/// for a decline (no placeholder phase).
/// </summary>
public interface IScopeResponseFilter
{
    EstimationResult Apply(EstimationResult result);
}

public class ScopeResponseFilter : IScopeResponseFilter
{
    private readonly int _lowConfidenceThreshold;
    private readonly bool _enabled;

    public ScopeResponseFilter(int lowConfidenceThreshold, bool enabled = true)
    {
        _lowConfidenceThreshold = lowConfidenceThreshold;
        _enabled = enabled;
    }

    public EstimationResult Apply(EstimationResult result)
    {
        if (!_enabled)
        {
            return result;
        }

        // Only re-classify a positive estimate; a self-declared decline is left untouched.
        if (result.Status != EstimationStatus.Estimated)
        {
            return result;
        }

        if (result.ConfidencePct >= _lowConfidenceThreshold)
        {
            return result;
        }

        string rationale = result.Summary.Length > 400 ? result.Summary[..400] : result.Summary;
        string summary =
            $"Insufficient information to estimate confidently (model confidence {result.ConfidencePct}%). " +
            $"Original rationale: {rationale}";

        return result with
        {
            Status = EstimationStatus.InsufficientInfo,
            Summary = summary.Length > 1200 ? summary[..1200] : summary,
            Phases = [],
            TotalDurationWeeks = 0,
            TotalCostEur = 0
        };
    }
}
