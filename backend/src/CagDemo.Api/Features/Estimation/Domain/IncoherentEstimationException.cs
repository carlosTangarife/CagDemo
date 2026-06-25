namespace CagDemo.Features.Estimation.Domain;

/// <summary>
/// Thrown when the LLM returns a successfully-deserialized <see cref="EstimationResult"/> that
/// fails business-coherence validation (e.g. totals do not match the sum of phases). The bad data
/// originated upstream (the model), so the Presentation layer maps this to <c>502 Bad Gateway</c>.
/// </summary>
public sealed class IncoherentEstimationException : Exception
{
    public IncoherentEstimationException(string message) : base(message) { }
}
