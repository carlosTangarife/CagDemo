using CagDemo.Features.Estimation.Domain;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class CallMetadataTests
{
    [Fact]
    public void Legacy_EightArg_Constructor_Defaults_CacheKind_None_And_NullScore()
    {
        // Backward compatibility: existing call sites use the 8-positional-arg form.
        var metadata = new CallMetadata("openai", "gpt-4o-mini", 100, 50, false, 1200, "stop", 0.01m);

        Assert.Equal(CacheKind.None, metadata.CacheKind);
        Assert.Null(metadata.SimilarityScore);
    }

    [Fact]
    public void Exact_Hit_Carries_CacheKind_Exact()
    {
        var metadata = new CallMetadata("cache", "redis", 0, 0, true, 0, null, 0m, CacheKind.Exact);

        Assert.Equal(CacheKind.Exact, metadata.CacheKind);
        Assert.True(metadata.FromCache);
        Assert.Null(metadata.SimilarityScore);
    }

    [Fact]
    public void Semantic_Hit_Carries_CacheKind_Semantic_And_Score()
    {
        var metadata = new CallMetadata(
            "cache", "pgvector", 0, 0, true, 0, null, 0m, CacheKind.Semantic, SimilarityScore: 0.94);

        Assert.Equal(CacheKind.Semantic, metadata.CacheKind);
        Assert.True(metadata.FromCache);
        Assert.Equal(0.94, metadata.SimilarityScore);
    }
}
