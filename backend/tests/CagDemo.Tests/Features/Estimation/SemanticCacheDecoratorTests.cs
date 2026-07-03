using CagDemo.Features.Estimation.Domain;
using CagDemo.Features.Estimation.Infrastructure;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class SemanticCacheDecoratorTests
{
    private static EstimationResult Estimated(string summary = "llm") => new(
        Summary: summary,
        TotalDurationWeeks: 10,
        TotalCostEur: 12_000,
        ConfidencePct: 80,
        Phases: [new Phase("Design", 4, 4_000, 90, ["a"]), new Phase("Build", 6, 8_000, 70, ["a"])])
    { Status = EstimationStatus.Estimated };

    private static EstimationResult Declined(EstimationStatus status) => new(
        Summary: "declined", TotalDurationWeeks: 0, TotalCostEur: 0, ConfidencePct: 0, Phases: [])
    { Status = status };

    private static EstimationRequest Request() =>
        new("Build a mobile app with login", ProjectType.MobileApp, DetailLevel.Medium, OutputFormat.PhasesTable);

    private static EstimationOutcome InnerOutcome(EstimationResult result) =>
        new(result, new CallMetadata("openai", "gpt-4o-mini", 100, 50, false, 1200, "stop", 0.01m));

    private static IEmbeddingGenerator<string, Embedding<float>> Generator()
    {
        var gen = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        gen.GenerateAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<EmbeddingGenerationOptions?>(), Arg.Any<CancellationToken>())
            .Returns(new GeneratedEmbeddings<Embedding<float>>([new Embedding<float>(new float[] { 0.1f, 0.2f, 0.3f })]));
        return gen;
    }

    private static SemanticCacheSettings Settings(bool shadow, double threshold = 0.90) => new()
    {
        Enabled = true,
        ShadowMode = shadow,
        SimilarityThreshold = threshold,
        TtlSeconds = 3600
    };

    private static SemanticCacheDecorator Build(
        IEstimationService inner,
        IEmbeddingGenerator<string, Embedding<float>> gen,
        ISemanticCacheStore store,
        SemanticCacheSettings settings,
        IMetricsRecorder? metrics = null) =>
        new(inner, gen, store, settings, "fingerprint",
            metrics ?? Substitute.For<IMetricsRecorder>(), NullLogger<SemanticCacheDecorator>.Instance);

    // (a) On L1 miss the decorator embeds the description and does a bucketed lookup.
    [Fact]
    public async Task Embeds_And_Looks_Up_On_Entry()
    {
        var inner = Substitute.For<IEstimationService>();
        inner.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(InnerOutcome(Estimated()));
        var gen = Generator();
        var store = Substitute.For<ISemanticCacheStore>();
        store.FindNearestAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<CancellationToken>())
            .Returns((SemanticCacheHit?)null);

        await Build(inner, gen, store, Settings(shadow: false)).ExecuteAsync(Request(), "ctx");

        await gen.Received(1).GenerateAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<EmbeddingGenerationOptions?>(), Arg.Any<CancellationToken>());
        await store.Received(1).FindNearestAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<CancellationToken>());
    }

    // (c) Enforce mode + above-threshold neighbor → serve cached, do NOT call inner.
    [Fact]
    public async Task Enforce_AboveThreshold_Serves_Cached_Without_Inner()
    {
        var inner = Substitute.For<IEstimationService>();
        var store = Substitute.For<ISemanticCacheStore>();
        store.FindNearestAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<CancellationToken>())
            .Returns(new SemanticCacheHit(Estimated("cached-neighbor"), 0.95));
        var metrics = Substitute.For<IMetricsRecorder>();

        var outcome = await Build(inner, Generator(), store, Settings(shadow: false), metrics).ExecuteAsync(Request(), "ctx");

        Assert.Equal("cached-neighbor", outcome.Result.Summary);
        Assert.Equal(CacheKind.Semantic, outcome.Metadata.CacheKind);
        Assert.Equal(0.95, outcome.Metadata.SimilarityScore);
        Assert.True(outcome.Metadata.FromCache);
        await inner.DidNotReceive().ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        metrics.Received(1).RecordSemanticLookup(0.95, true);
    }

    // (b) Shadow mode + above-threshold neighbor → still calls inner, still writes, returns LLM result.
    [Fact]
    public async Task Shadow_AboveThreshold_Calls_Inner_And_Writes_And_Returns_Llm()
    {
        var inner = Substitute.For<IEstimationService>();
        inner.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(InnerOutcome(Estimated("fresh-llm")));
        var store = Substitute.For<ISemanticCacheStore>();
        store.FindNearestAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<CancellationToken>())
            .Returns(new SemanticCacheHit(Estimated("cached-neighbor"), 0.99));
        var metrics = Substitute.For<IMetricsRecorder>();

        var outcome = await Build(inner, Generator(), store, Settings(shadow: true), metrics).ExecuteAsync(Request(), "ctx");

        Assert.Equal("fresh-llm", outcome.Result.Summary);
        Assert.Equal(CacheKind.None, outcome.Metadata.CacheKind);
        await inner.Received(1).ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await store.Received(1).WriteAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<EstimationResult>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
        metrics.Received(1).RecordSemanticLookup(0.99, true); // "would bypass" is true even in shadow
    }

    // (d) Below-threshold neighbor → miss → inner called, result written.
    [Fact]
    public async Task BelowThreshold_Falls_Through_To_Inner()
    {
        var inner = Substitute.For<IEstimationService>();
        inner.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(InnerOutcome(Estimated()));
        var store = Substitute.For<ISemanticCacheStore>();
        store.FindNearestAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<CancellationToken>())
            .Returns(new SemanticCacheHit(Estimated("too-far"), 0.50));
        var metrics = Substitute.For<IMetricsRecorder>();

        var outcome = await Build(inner, Generator(), store, Settings(shadow: false), metrics).ExecuteAsync(Request(), "ctx");

        Assert.Equal(CacheKind.None, outcome.Metadata.CacheKind);
        await inner.Received(1).ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        metrics.Received(1).RecordSemanticLookup(0.50, false);
    }

    // 7.2 — declines are never written.
    [Theory]
    [InlineData(EstimationStatus.OutOfScope)]
    [InlineData(EstimationStatus.InsufficientInfo)]
    public async Task Declines_Are_Not_Written(EstimationStatus status)
    {
        var inner = Substitute.For<IEstimationService>();
        inner.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(InnerOutcome(Declined(status)));
        var store = Substitute.For<ISemanticCacheStore>();
        store.FindNearestAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<CancellationToken>())
            .Returns((SemanticCacheHit?)null);

        await Build(inner, Generator(), store, Settings(shadow: true)).ExecuteAsync(Request(), "ctx");

        await store.DidNotReceive().WriteAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<EstimationResult>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    // 7.3 — fail-open when the embedding generator throws.
    [Fact]
    public async Task Embedding_Failure_Falls_Open_To_Inner()
    {
        var inner = Substitute.For<IEstimationService>();
        inner.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(InnerOutcome(Estimated()));
        var gen = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        gen.GenerateAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<EmbeddingGenerationOptions?>(), Arg.Any<CancellationToken>())
            .Returns<GeneratedEmbeddings<Embedding<float>>>(_ => throw new InvalidOperationException("embed API down"));
        var store = Substitute.For<ISemanticCacheStore>();

        var outcome = await Build(inner, gen, store, Settings(shadow: false)).ExecuteAsync(Request(), "ctx");

        Assert.Equal("llm", outcome.Result.Summary);
        await inner.Received(1).ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await store.DidNotReceive().FindNearestAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<CancellationToken>());
    }

    // 7.3 — fail-open when the store lookup throws.
    [Fact]
    public async Task Store_Lookup_Failure_Falls_Open_To_Inner()
    {
        var inner = Substitute.For<IEstimationService>();
        inner.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(InnerOutcome(Estimated()));
        var store = Substitute.For<ISemanticCacheStore>();
        store.FindNearestAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<CancellationToken>())
            .Returns<SemanticCacheHit?>(_ => throw new InvalidOperationException("pg down"));

        var outcome = await Build(inner, Generator(), store, Settings(shadow: false)).ExecuteAsync(Request(), "ctx");

        Assert.Equal(CacheKind.None, outcome.Metadata.CacheKind);
        await inner.Received(1).ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // 7.3 — a write failure must not fail the request.
    [Fact]
    public async Task Store_Write_Failure_Does_Not_Fail_Request()
    {
        var inner = Substitute.For<IEstimationService>();
        inner.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(InnerOutcome(Estimated("survived")));
        var store = Substitute.For<ISemanticCacheStore>();
        store.FindNearestAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<CancellationToken>())
            .Returns((SemanticCacheHit?)null);
        store.WriteAsync(Arg.Any<SemanticBucket>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<EstimationResult>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new InvalidOperationException("write failed"));

        var outcome = await Build(inner, Generator(), store, Settings(shadow: false)).ExecuteAsync(Request(), "ctx");

        Assert.Equal("survived", outcome.Result.Summary);
    }
}
