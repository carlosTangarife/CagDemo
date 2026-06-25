using System.Text.Json.Serialization;

namespace CagDemo.Features.Estimation.Domain;

/// <summary>
/// Discriminates the kind of estimation outcome. A strongly-typed result cannot represent
/// "I declined" with zeros + empty phases the way an untyped sentinel could (those shapes would
/// violate the coherence rules), so the degraded outcome is modelled explicitly.
/// <list type="bullet">
/// <item><c>Estimated</c> — a real estimate with phases and non-zero totals.</item>
/// <item><c>OutOfScope</c> — the request is not a software project; declined gracefully.</item>
/// <item><c>InsufficientInfo</c> — software, but too vague to estimate; declined gracefully.</item>
/// </list>
/// Serialized as a string everywhere (HTTP, cache, LLM schema) regardless of ambient options.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<EstimationStatus>))]
public enum EstimationStatus
{
    Estimated,
    OutOfScope,
    InsufficientInfo
}
