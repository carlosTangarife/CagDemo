using System.Security.Cryptography;
using System.Text;
using CagDemo.Infrastructure.Ai;

namespace CagDemo.Features.Estimation.Infrastructure;

/// <summary>
/// Computes a short, stable fingerprint of the active model + prompt template set.
/// It is folded into the Redis cache key so that changing the provider, model,
/// prompt version, or any template file automatically invalidates cached estimations.
/// Templates are read from <c>{contentRootPath}/Templates/{version}</c> — the same copy
/// the renderer renders — so the fingerprint always matches what is actually sent to the LLM.
/// </summary>
internal static class ModelFingerprint
{
    public static string Compute(LlmSettings settings, string contentRootPath)
    {
        string provider = settings.Resilience.PrimaryProvider.ToLowerInvariant();

        // Resolve the active model for the primary provider. LmStudio providers are keyed by a
        // configurable Name, so fall back to a case-insensitive lookup over the LmStudio array —
        // otherwise a local-model swap (same Name, different Model) would not invalidate the cache.
        string model = provider switch
        {
            "gemini" => settings.Gemini.Model,
            "anthropic" => settings.Anthropic.Model,
            "openai" => settings.OpenAI.Model,
            _ => settings.LmStudio.FirstOrDefault(e =>
                     string.Equals(e.Name, provider, StringComparison.OrdinalIgnoreCase))?.Model
                 ?? "unknown"
        };

        string version = settings.PromptVersion;
        string templatesDir = Path.Combine(contentRootPath, "Templates", version);

        string systemContent = ReadIfExists(Path.Combine(templatesDir, "system.j2"));
        string userContent = ReadIfExists(Path.Combine(templatesDir, "user.j2"));
        string examplesContent = ReadIfExists(Path.Combine(templatesDir, "examples.j2"));

        string raw = $"{provider}|{model}|{version}|{systemContent}|{userContent}|{examplesContent}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash)[..8];
    }

    private static string ReadIfExists(string path) =>
        File.Exists(path) ? File.ReadAllText(path) : string.Empty;
}
