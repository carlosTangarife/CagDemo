using System.Text.RegularExpressions;
using CagDemo.Framework;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CagDemo.Infrastructure.Moderation;

/// <summary>
/// Default input guardrail: deterministic local heuristics (prompt-injection patterns + PII regex)
/// plus an optional OpenAI Moderation API call. Each fired check records a metric and, unless in
/// shadow mode, throws <see cref="InputModerationException"/> with the matching error code.
/// </summary>
public partial class InputModerator : IInputModerator
{
    // Regex-based (whitespace-robust, more variants than a substring blocklist). Case-insensitive.
    // Adapted from the course reference set + our own template delimiter (`project_description`).
    private static Regex[] InjectionPatterns =>
    [
        IgnoreInstructionsRegex(),
        InstructionTagRegex(),
        ProjectDescriptionTagRegex(),
        NewInstructionsRegex(),
        ForgetRegex(),
        YouAreNowRegex(),
        DisregardRegex()
    ];

    private readonly ModerationSettings _settings;
    private readonly IContentModerationClient? _moderationClient;
    private readonly IMetricsRecorder _metrics;
    private readonly ILogger<InputModerator> _logger;

    public InputModerator(
        IOptions<ModerationSettings> settings,
        IMetricsRecorder metrics,
        ILogger<InputModerator> logger,
        IContentModerationClient? moderationClient = null)
    {
        _settings = settings.Value;
        _metrics = metrics;
        _logger = logger;
        _moderationClient = moderationClient;
    }

    public async Task ValidateAsync(string description, CancellationToken cancellationToken = default)
    {
        if (!_settings.Enabled || string.IsNullOrWhiteSpace(description))
        {
            return;
        }

        foreach (Regex pattern in InjectionPatterns)
        {
            Match match = pattern.Match(description);
            if (match.Success)
            {
                string snippet = match.Value.Length > 60 ? match.Value[..60] : match.Value;
                Handle(ApiErrorCodes.PromptInjection, $"Possible prompt injection detected: '{snippet}'");
            }
        }

        string? pii = DetectPii(description);
        if (pii is not null)
        {
            Handle(ApiErrorCodes.PiiDetected, $"Possible PII detected ({pii}). Remove personal data and retry.");
        }

        if (_settings.UseOpenAiModeration && _moderationClient is not null)
        {
            bool flagged;
            try
            {
                flagged = await _moderationClient.IsFlaggedAsync(description, cancellationToken);
            }
            catch (Exception ex)
            {
                // Fail-open: the moderation API being down must not take the whole endpoint down.
                // Heuristics + the robust prompt still apply. Logged so the gap is visible.
                _logger.LogWarning(ex, "[Moderation] API unavailable — skipping content moderation");
                return;
            }

            if (flagged)
            {
                Handle(ApiErrorCodes.ModerationFlagged, "Description flagged by the moderation API");
            }
        }
    }

    // Records the trigger and, unless shadow mode, throws. In shadow mode it logs and returns so
    // the request continues — "log first, block later".
    private void Handle(string code, string message)
    {
        string action = _settings.ShadowMode ? "shadow" : "enforce";
        _metrics.RecordGuardrailTrigger(code, action);
        _logger.LogWarning("[Moderation] {Action} {Code}: {Message}", action, code, message);

        if (!_settings.ShadowMode)
        {
            throw new InputModerationException(code, message);
        }
    }

    // Ordered, high-confidence structured PII patterns. Each only matches a *shape* (regex sees form,
    // not meaning), so the set is deliberately conservative to avoid false-positives that would block
    // legitimate estimates. Free-form PII (names, street addresses) is NOT matchable here — see the
    // class remarks; that needs an NLP/LLM detector behind IContentModerationClient.
    private static (string Label, Regex Pattern)[] PiiPatterns =>
    [
        ("email", EmailRegex()),
        ("iban", IbanRegex()),
        ("credit_card", CreditCardRegex()),
        ("ssn", SsnRegex()),
        ("national_id", NationalIdRegex()),
        ("phone", PhoneRegex())
    ];

    private static string? DetectPii(string text)
    {
        foreach ((string label, Regex pattern) in PiiPatterns)
        {
            if (pattern.IsMatch(text))
            {
                return label;
            }
        }
        return null;
    }

    // --- Prompt-injection patterns (case-insensitive) ---

    // "ignore all previous instructions", "ignore the rules", "ignore   all   prior rules".
    // One-or-more adjectives so multi-word variants (all + previous) still match.
    [GeneratedRegex(@"ignore\s+((previous|prior|all|the)\s+)+(instructions?|prompts?|rules?)", RegexOptions.IgnoreCase)]
    private static partial Regex IgnoreInstructionsRegex();

    // Generic instruction/system/prompt tag injection: "<system>", "</instructions>", "<prompt>".
    [GeneratedRegex(@"</?\s*(system|instructions?|prompt)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex InstructionTagRegex();

    // Our own template delimiter — a closing/opening `project_description` tag in user input.
    [GeneratedRegex(@"</?\s*project_description\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex ProjectDescriptionTagRegex();

    // "new instructions:", "new instruction -", "new instructions."
    [GeneratedRegex(@"new\s+instructions?\s*[:.\-]", RegexOptions.IgnoreCase)]
    private static partial Regex NewInstructionsRegex();

    // "forget everything", "forget all", "forget previous".
    [GeneratedRegex(@"forget\s+(everything|all|previous)", RegexOptions.IgnoreCase)]
    private static partial Regex ForgetRegex();

    // Role-hijack: "you are now …".
    [GeneratedRegex(@"\byou\s+are\s+now\b", RegexOptions.IgnoreCase)]
    private static partial Regex YouAreNowRegex();

    // "disregard … (instructions|rules|context|previous|prior)" within a short window.
    [GeneratedRegex(@"\bdisregard\b.{0,40}\b(instructions?|prompts?|rules?|context|previous|prior)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex DisregardRegex();

    [GeneratedRegex(@"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b")]
    private static partial Regex EmailRegex();

    // IBAN: two-letter country code, two check digits, then 10-30 alphanumerics.
    [GeneratedRegex(@"\b[A-Z]{2}\d{2}[A-Z0-9]{10,30}\b")]
    private static partial Regex IbanRegex();

    // Credit card: four groups of four (with space/dash separators) or a plain 16-digit run.
    // The grouping/length requirement keeps plain numbers like "12000 users" from matching.
    [GeneratedRegex(@"\b(?:\d{4}[ -]\d{4}[ -]\d{4}[ -]\d{4}|\d{16})\b")]
    private static partial Regex CreditCardRegex();

    // US Social Security Number: 3-2-4 with dashes (distinctive, low false-positive rate).
    [GeneratedRegex(@"\b\d{3}-\d{2}-\d{4}\b")]
    private static partial Regex SsnRegex();

    // Spanish national IDs: DNI (8 digits + control letter) and NIE (X/Y/Z + 7 digits + letter).
    [GeneratedRegex(@"\b(?:[XYZ]\d{7}[A-Z]|\d{8}[A-Z])\b", RegexOptions.IgnoreCase)]
    private static partial Regex NationalIdRegex();

    // Phone: an international "+" number, or a (xxx) xxx-xxxx style. Formatted on purpose to avoid
    // matching plain large numbers like "12000 users" (false-positive reduction).
    [GeneratedRegex(@"(\+\d[\d\s().-]{7,}\d)|(\(\d{3}\)\s?\d{3}[\s-]?\d{4})")]
    private static partial Regex PhoneRegex();
}
