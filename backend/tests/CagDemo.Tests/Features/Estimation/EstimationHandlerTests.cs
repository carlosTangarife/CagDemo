using CagDemo.Features.Estimation.Application;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Cache;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class EstimationHandlerTests
{
    private static EstimationResult Coherent() => new(
        "A solid plan", 10, 12_000, 80,
        [new Phase("Design", 4, 4_000, 90, ["a"]), new Phase("Build", 6, 8_000, 70, ["a"])]);

    private static CallMetadata Meta(bool fromCache = false, string? finishReason = "stop") =>
        new("openai", "gpt-4o-mini", 100, 200, fromCache, 0, finishReason, 0);

    private static EstimationRequest Request() =>
        new("Build a real web application now", ProjectType.WebSaaS, DetailLevel.Medium, OutputFormat.PhasesTable);

    private static EstimationHandler Build(
        IEstimationService estimation,
        IMetricsRecorder? metrics = null,
        IPricingService? pricing = null,
        string promptVersion = "v2")
    {
        var cache = Substitute.For<ICacheService>();
        cache.GetConsolidatedCacheAsync().Returns(Task.FromResult("context"));

        if (pricing is null)
        {
            pricing = Substitute.For<IPricingService>();
            pricing.CalculateCost(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<int>()).Returns(0m);
        }

        return new EstimationHandler(
            cache,
            estimation,
            pricing,
            metrics ?? Substitute.For<IMetricsRecorder>(),
            new EstimationResultValidator(),
            Options.Create(new LlmSettings { PromptVersion = promptVersion }),
            NullLogger<EstimationHandler>.Instance);
    }

    [Fact]
    public async Task ValidResult_ReturnsResponse_WithPromptVersion_AndEnrichedCost()
    {
        var estimation = Substitute.For<IEstimationService>();
        estimation.ExecuteAsync(Arg.Any<EstimationRequest>(), "context", Arg.Any<CancellationToken>())
            .Returns(new EstimationOutcome(Coherent(), Meta()));
        var pricing = Substitute.For<IPricingService>();
        pricing.CalculateCost("openai", 100, 200).Returns(0.5m);

        EstimationHandler handler = Build(estimation, pricing: pricing, promptVersion: "v9");
        EstimationResponse response = await handler.HandleAsync(Request());

        Assert.Equal("v9", response.PromptVersion);
        Assert.Equal("openai", response.Metadata.Provider);
        Assert.Equal(0.5m, response.Metadata.CostEstimateUsd);
        Assert.Equal(2, response.Result.Phases.Count);
        await estimation.Received(1).ExecuteAsync(Arg.Any<EstimationRequest>(), "context", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NonCacheCall_RecordsMetrics()
    {
        var estimation = Substitute.For<IEstimationService>();
        estimation.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new EstimationOutcome(Coherent(), Meta(fromCache: false)));
        var metrics = Substitute.For<IMetricsRecorder>();

        await Build(estimation, metrics).HandleAsync(Request());

        metrics.Received(1).RecordLlmCall("openai", "gpt-4o-mini", 100, 200, Arg.Any<long>());
        metrics.Received(1).RecordCost("openai", "gpt-4o-mini", Arg.Any<double>());
        metrics.Received(1).RecordFinishReason("openai", "gpt-4o-mini", "stop");
    }

    [Fact]
    public async Task CacheHit_DoesNotRecordMetrics()
    {
        var estimation = Substitute.For<IEstimationService>();
        estimation.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new EstimationOutcome(Coherent(), Meta(fromCache: true)));
        var metrics = Substitute.For<IMetricsRecorder>();

        await Build(estimation, metrics).HandleAsync(Request());

        metrics.DidNotReceive().RecordLlmCall(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<long>());
    }

    [Fact]
    public async Task NullFinishReason_SkipsFinishReasonMetric()
    {
        var estimation = Substitute.For<IEstimationService>();
        estimation.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new EstimationOutcome(Coherent(), Meta(finishReason: null)));
        var metrics = Substitute.For<IMetricsRecorder>();

        await Build(estimation, metrics).HandleAsync(Request());

        metrics.DidNotReceive().RecordFinishReason(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task IncoherentResult_Throws_AndRecordsNoMetrics()
    {
        var incoherent = Coherent() with { TotalCostEur = 1_000 }; // phases sum 12_000
        var estimation = Substitute.For<IEstimationService>();
        estimation.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new EstimationOutcome(incoherent, Meta()));
        var metrics = Substitute.For<IMetricsRecorder>();

        var handler = Build(estimation, metrics);

        await Assert.ThrowsAsync<IncoherentEstimationException>(() => handler.HandleAsync(Request()));
        metrics.DidNotReceive().RecordLlmCall(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<long>());
    }

    [Fact]
    public async Task ServiceDegraded_Propagates()
    {
        var estimation = Substitute.For<IEstimationService>();
        estimation.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<EstimationOutcome>(_ => throw new ServiceDegradedException("down"));

        var handler = Build(estimation);

        await Assert.ThrowsAsync<ServiceDegradedException>(() => handler.HandleAsync(Request()));
    }
}
