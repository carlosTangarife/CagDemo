namespace CagDemo.Features.Estimation.Domain;

/// <summary>
/// Public, typed response shape returned by the /estimate endpoint.
/// Wraps the rich domain result, the call metadata (provider, model, tokens,
/// duration, cost, cache status) and the prompt version that produced it.
/// </summary>
public record EstimationResponse(EstimationResult Result, CallMetadata Metadata, string PromptVersion);
