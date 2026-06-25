namespace CagDemo.Framework;

/// <summary>
/// Uniform error payload for every non-success response. <see cref="Code"/> is a stable,
/// machine-readable discriminator so the frontend can pick the right UX (message, icon, action)
/// without parsing <see cref="Error"/>. Serialized camelCase: <c>{ "error": ..., "code": ... }</c>.
/// </summary>
public record ApiError(string Error, string Code);

/// <summary>Canonical <see cref="ApiError.Code"/> values returned by the API.</summary>
public static class ApiErrorCodes
{
    public const string Validation = "validation";
    public const string ModerationFlagged = "moderation_flagged";
    public const string PromptInjection = "prompt_injection";
    public const string PiiDetected = "pii_detected";
    public const string Incoherent = "incoherent";
    public const string Degraded = "degraded";
}
