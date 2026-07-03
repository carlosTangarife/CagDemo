using System.Text;
using System.Text.Json;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Features.Estimation.Infrastructure;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

/// <summary>
/// Verifies the ordering of the two-cache chain: ExactMatch (L1) → Semantic (L2) → pipeline (LLM).
/// L1 must short-circuit before L2 pays for an embedding; L2 (enforce) must short-circuit before the LLM.
/// </summary>
public class CacheChainCompositionTests
{
    private static EstimationResult Estimated(string summary) => new(
        Summary: summary, TotalDurationWeeks: 10, TotalCostEur: 12_000, ConfidencePct: 80,
        Phases: [new Phase("Build", 10, 12_000, 80, ["a"])])
    { Status = EstimationStatus.Estimated };

    private static EstimationRequest Request() =>
        new("Build a mobile app with login", ProjectType.MobileApp, DetailLevel.Medium, OutputFormat.PhasesTable);

    private static IEmbeddingGenerator<string, Embedding<float>> Generator()
    {
        var gen = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        gen.GenerateAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<EmbeddingGenerationOptions?>(), Arg.Any<CancellationToken>())
            .Returns(new GeneratedEmbeddings<Embedding<float>>([new Embedding<float>(new float[] { 0.1f, 0.2f })]));
        return gen;
    }

    private static IEstimationService BuildChain(
        IEstimationService pipeline,
        IEmbeddingGenerator<string, Embedding<float>> gen,
        ISemanticCacheStore store,
        IDistributedCache cache)
    {
        var settings = new SemanticCacheSettings { Enabled = true, ShadowMode = false, SimilarityThreshold = 0.90 };
        var semantic = new SemanticCacheDecorator(
            pipeline, gen, store, settings, "fp",
            Substitute.For<IMetricsRecorder>(), NullLogger<SemanticCacheDecorator>.Instance);
        return new ExactMatchCacheDecorator(
            semantic, cache, ttlSeconds: 60, NullLogger<ExactMatchCacheDecorator>.Instance,
            Substitute.For<IMetricsRecorder>(), "fp");
    }

    [Fact]
    public async Task Exact_Hit_ShortCircuits_Before_Embedding_And_Pipeline()
    {
        var pipeline = Substitute.For<IEstimationService>();
        var gen = Generator();
        var store = Substitute.For<ISemanticCacheStore>();
        var cache = Substitute.For<IDistributedCache>();
        cache.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(Estimated("l1"))));

        var outcome = await BuildChain(pipeline, gen, store, cache).ExecuteAsync(Request(), "ctx");

        Assert.Equal(CacheKind.Exact, outcome.Metadata.CacheKind);
        await gen.DidNotReceive().GenerateAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<EmbeddingGenerationOptions?>(), Arg.Any<CancellationToken>());
        await store.DidNotReceive().FindNearestAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<CancellationToken>());
        await pipeline.DidNotReceive().ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Exact_Miss_Semantic_Hit_ShortCircuits_Before_Pipeline()
    {
        var pipeline = Substitute.For<IEstimationService>();
        var store = Substitute.For<ISemanticCacheStore>();
        store.FindNearestAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<CancellationToken>())
            .Returns(new SemanticCacheHit(Estimated("l2"), 0.97));
        var cache = Substitute.For<IDistributedCache>();
        cache.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((byte[]?)null);

        var outcome = await BuildChain(pipeline, Generator(), store, cache).ExecuteAsync(Request(), "ctx");

        Assert.Equal(CacheKind.Semantic, outcome.Metadata.CacheKind);
        Assert.Equal("l2", outcome.Result.Summary);
        await pipeline.DidNotReceive().ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Full_Miss_Reaches_Pipeline()
    {
        var pipeline = Substitute.For<IEstimationService>();
        pipeline.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new EstimationOutcome(Estimated("llm"), new CallMetadata("openai", "m", 1, 1, false, 0, "stop", 0)));
        var store = Substitute.For<ISemanticCacheStore>();
        store.FindNearestAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<CancellationToken>())
            .Returns((SemanticCacheHit?)null);
        var cache = Substitute.For<IDistributedCache>();
        cache.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((byte[]?)null);

        var outcome = await BuildChain(pipeline, Generator(), store, cache).ExecuteAsync(Request(), "ctx");

        Assert.Equal(CacheKind.None, outcome.Metadata.CacheKind);
        Assert.Equal("llm", outcome.Result.Summary);
        await pipeline.Received(1).ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
