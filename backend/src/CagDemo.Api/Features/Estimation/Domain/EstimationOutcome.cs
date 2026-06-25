namespace CagDemo.Features.Estimation.Domain;

/// <summary>
/// Internal carrier returned by <see cref="IEstimationService"/>: the pure
/// <see cref="EstimationResult"/> plus the <see cref="CallMetadata"/> for the call.
/// Keeps EstimationResult free of transport/observability concerns (design D4).
/// </summary>
public record EstimationOutcome(EstimationResult Result, CallMetadata Metadata);
