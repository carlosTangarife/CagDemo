using CagDemo.Features.Estimation.Application;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Features.Estimation.Presentation;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Cache;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class EstimationEndpointTests
{
    private static EstimationResult CoherentResult() => new(
        Summary: "A solid plan",
        TotalDurationWeeks: 10,
        TotalCostEur: 12_000,
        ConfidencePct: 80,
        Phases:
        [
            new Phase("Design", 4, 4_000, 90, ["assumption"]),
            new Phase("Build", 6, 8_000, 70, ["assumption"])
        ]);

    private static CallMetadata Meta() =>
        new("openai", "gpt-4o-mini", 100, 200, false, 0, "stop", 0);

    private static Task<IResult> Invoke(
        IEstimationService estimation,
        EstimationRequest request) =>
        EstimationEndpoint.HandleAsync(
            request,
            estimation,
            CacheStub(),
            Substitute.For<IMetricsRecorder>(),
            PricingStub(),
            new EstimationRequestValidator(),
            new EstimationResultValidator(),
            Options.Create(new LlmSettings()),
            NullLogger<EstimationEndpoint>.Instance,
            CancellationToken.None);

    private static ICacheService CacheStub()
    {
        var cache = Substitute.For<ICacheService>();
        cache.GetConsolidatedCacheAsync().Returns(Task.FromResult("context"));
        return cache;
    }

    private static IPricingService PricingStub()
    {
        var pricing = Substitute.For<IPricingService>();
        pricing.CalculateCost(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<int>()).Returns(0m);
        return pricing;
    }

    [Fact]
    public async Task ValidRequest_And_CoherentResult_Returns200()
    {
        var estimation = Substitute.For<IEstimationService>();
        estimation.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new EstimationOutcome(CoherentResult(), Meta()));

        var request = new EstimationRequest("Build a real web application now", ProjectType.WebSaaS, DetailLevel.Medium, OutputFormat.PhasesTable);
        IResult result = await Invoke(estimation, request);

        var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
        Assert.Equal(200, status.StatusCode);
        var value = Assert.IsAssignableFrom<IValueHttpResult>(result);
        var response = Assert.IsType<EstimationResponse>(value.Value);
        Assert.Equal("v1", response.PromptVersion);
        Assert.Equal(2, response.Result.Phases.Count);
        Assert.Equal("openai", response.Metadata.Provider);
        Assert.Equal("gpt-4o-mini", response.Metadata.Model);
        Assert.False(response.Metadata.FromCache);
    }

    [Fact]
    public async Task InvalidRequest_Returns400_And_DoesNotCallLlm()
    {
        var estimation = Substitute.For<IEstimationService>();

        var request = new EstimationRequest("short", ProjectType.WebSaaS, DetailLevel.Medium, OutputFormat.PhasesTable);
        IResult result = await Invoke(estimation, request);

        var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
        Assert.Equal(400, status.StatusCode);
        await estimation.DidNotReceive().ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IncoherentResult_ReturnsProblem500()
    {
        var incoherent = CoherentResult() with { TotalCostEur = 1_000 }; // phases sum 12_000
        var estimation = Substitute.For<IEstimationService>();
        estimation.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new EstimationOutcome(incoherent, Meta()));

        var request = new EstimationRequest("Build a real web application now", ProjectType.WebSaaS, DetailLevel.Medium, OutputFormat.PhasesTable);
        IResult result = await Invoke(estimation, request);

        var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
        Assert.Equal(500, status.StatusCode);
    }
}
