using System.Security.Cryptography;
using System.Text;
using CagDemo.Features.Estimation.Infrastructure;
using CagDemo.Infrastructure.Ai;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public sealed class ModelFingerprintTests : IDisposable
{
    private readonly string _root;

    public ModelFingerprintTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "CagDemoFingerprint", Guid.NewGuid().ToString());
        string dir = Path.Combine(_root, "Templates", "v2");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "system.j2"), "system body");
        File.WriteAllText(Path.Combine(dir, "user.j2"), "user body");
        File.WriteAllText(Path.Combine(dir, "examples.j2"), "examples body");
    }

    private static LlmSettings Settings() => new()
    {
        Gemini = new ProviderSettings { Model = "gemini-2.5-flash" },
        PromptVersion = "v2",
        Resilience = new ResilienceSettings { PrimaryProvider = "gemini" }
    };

    [Fact]
    public void Compute_ReadsTemplatesFromContentRoot_AndMatchesKnownHash()
    {
        string actual = ModelFingerprint.Compute(Settings(), _root);

        string raw = "gemini|gemini-2.5-flash|v2|system body|user body|examples body";
        string expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..8];

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Compute_IsDeterministic_ForSameInputs()
    {
        Assert.Equal(ModelFingerprint.Compute(Settings(), _root), ModelFingerprint.Compute(Settings(), _root));
    }

    [Fact]
    public void Compute_ChangesWhenTemplateChanges()
    {
        string before = ModelFingerprint.Compute(Settings(), _root);
        File.WriteAllText(Path.Combine(_root, "Templates", "v2", "system.j2"), "different system body");
        string after = ModelFingerprint.Compute(Settings(), _root);

        Assert.NotEqual(before, after);
    }

    [Fact]
    public void Compute_LmStudioPrimary_ResolvesModelByName()
    {
        var withLmStudio = new LlmSettings
        {
            PromptVersion = "v2",
            LmStudio =
            [
                new LmStudioProviderSettings { Name = "llama3", Model = "llama-3.2-3b-instruct" },
                new LmStudioProviderSettings { Name = "phi3", Model = "phi-3-mini" }
            ],
            Resilience = new ResilienceSettings { PrimaryProvider = "llama3" }
        };

        string raw = "llama3|llama-3.2-3b-instruct|v2|system body|user body|examples body";
        string expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..8];

        Assert.Equal(expected, ModelFingerprint.Compute(withLmStudio, _root));
    }

    [Fact]
    public void Compute_LmStudioModelSwap_SameName_ChangesFingerprint()
    {
        var before = new LlmSettings
        {
            PromptVersion = "v2",
            LmStudio = [new LmStudioProviderSettings { Name = "llama3", Model = "llama-3.2-3b-instruct" }],
            Resilience = new ResilienceSettings { PrimaryProvider = "llama3" }
        };
        var after = new LlmSettings
        {
            PromptVersion = "v2",
            LmStudio = [new LmStudioProviderSettings { Name = "llama3", Model = "llama-3.1-8b-instruct" }],
            Resilience = new ResilienceSettings { PrimaryProvider = "llama3" }
        };

        Assert.NotEqual(ModelFingerprint.Compute(before, _root), ModelFingerprint.Compute(after, _root));
    }

    [Fact]
    public void Compute_DiffersBetween_V2_And_V3_PromptVersions()
    {
        // v3 adds the <scope>/<honesty> block, so switching PromptVersion must self-invalidate the
        // cache (different fingerprint) — both because the version string and the system content differ.
        string v3dir = Path.Combine(_root, "Templates", "v3");
        Directory.CreateDirectory(v3dir);
        File.WriteAllText(Path.Combine(v3dir, "system.j2"), "system body\n<scope>set status</scope>");
        File.WriteAllText(Path.Combine(v3dir, "user.j2"), "user body");
        File.WriteAllText(Path.Combine(v3dir, "examples.j2"), "examples body");

        var v2Settings = Settings();
        var v3Settings = new LlmSettings
        {
            Gemini = new ProviderSettings { Model = "gemini-2.5-flash" },
            PromptVersion = "v3",
            Resilience = new ResilienceSettings { PrimaryProvider = "gemini" }
        };

        Assert.NotEqual(ModelFingerprint.Compute(v2Settings, _root), ModelFingerprint.Compute(v3Settings, _root));
    }

    [Fact]
    public void Compute_UnknownPrimaryProvider_FallsBackToUnknownModel()
    {
        var withUnknown = new LlmSettings
        {
            PromptVersion = "v2",
            Resilience = new ResilienceSettings { PrimaryProvider = "mystery" }
        };

        string raw = "mystery|unknown|v2|system body|user body|examples body";
        string expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..8];

        Assert.Equal(expected, ModelFingerprint.Compute(withUnknown, _root));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
