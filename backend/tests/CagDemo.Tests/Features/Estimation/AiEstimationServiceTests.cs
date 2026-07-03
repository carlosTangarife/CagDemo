using CagDemo.Features.Estimation.Application;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Templates;
using Microsoft.Extensions.AI;
using NSubstitute;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class AiEstimationServiceTests
{
    private const string CoherentJson =
        """{"status":"Estimated","summary":"ok","totalDurationWeeks":10,"totalCostEur":12000,"confidencePct":80,"phases":[{"name":"Design","durationWeeks":4,"costEur":4000,"confidencePct":90,"assumptions":["a"]},{"name":"Build","durationWeeks":6,"costEur":8000,"confidencePct":70,"assumptions":["a"]}]}""";

    // Estimated but totals do not match the sum of phases -> fails business validation.
    private const string IncoherentJson =
        """{"status":"Estimated","summary":"bad","totalDurationWeeks":10,"totalCostEur":1000,"confidencePct":80,"phases":[{"name":"Design","durationWeeks":4,"costEur":4000,"confidencePct":90,"assumptions":["a"]},{"name":"Build","durationWeeks":6,"costEur":8000,"confidencePct":70,"assumptions":["a"]}]}""";

    private const string OutOfScopeJson =
        """{"status":"OutOfScope","summary":"Out of scope: not a software project","totalDurationWeeks":0,"totalCostEur":0,"confidencePct":0,"phases":[]}""";

    // Coherent (totals reconcile) but low confidence -> passes validation, then the scope filter fires.
    private const string LowConfidenceJson =
        """{"status":"Estimated","summary":"maybe","totalDurationWeeks":10,"totalCostEur":12000,"confidencePct":20,"phases":[{"name":"Design","durationWeeks":4,"costEur":4000,"confidencePct":20,"assumptions":["a"]},{"name":"Build","durationWeeks":6,"costEur":8000,"confidencePct":20,"assumptions":["a"]}]}""";

    private static ChatResponse Resp(string json) => new(new ChatMessage(ChatRole.Assistant, json));

    private static (AiEstimationService Service, IChatClient Client, IMetricsRecorder Metrics) Build(int maxContentRetries)
    {
        var client = Substitute.For<IChatClient>();

        var renderer = Substitute.For<ITemplateRenderer>();
        renderer.RenderPromptsAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<EstimationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(string, string)>(("system", "user")));

        var metrics = Substitute.For<IMetricsRecorder>();

        var service = new AiEstimationService(
            client, renderer, "v3", new EstimationResultValidator(), metrics,
            maxContentRetries: maxContentRetries, defaultOptions: null, provider: "test", model: "m");

        return (service, client, metrics);
    }

    private static EstimationRequest Request() =>
        new("Build a real web application now", ProjectType.WebSaaS, DetailLevel.Medium, OutputFormat.PhasesTable);

    [Fact]
    public async Task IncoherentThenCoherent_RetriesWithFeedback_ThenReturns()
    {
        var (service, client, metrics) = Build(maxContentRetries: 2);
        client.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(Resp(IncoherentJson)), _ => Task.FromResult(Resp(CoherentJson)));

        EstimationOutcome outcome = await service.ExecuteAsync(Request(), "context");

        Assert.Equal(EstimationStatus.Estimated, outcome.Result.Status);
        Assert.Equal(12_000, outcome.Result.TotalCostEur);
        await client.Received(2).GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>());
        metrics.Received(1).RecordContentRetry("test", 1, "validation");
    }

    [Fact]
    public async Task ValidDecline_ReturnsImmediately_WithoutRetry()
    {
        var (service, client, metrics) = Build(maxContentRetries: 2);
        client.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(Resp(OutOfScopeJson)));

        EstimationOutcome outcome = await service.ExecuteAsync(Request(), "context");

        Assert.Equal(EstimationStatus.OutOfScope, outcome.Result.Status);
        Assert.Empty(outcome.Result.Phases);
        await client.Received(1).GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>());
        metrics.DidNotReceive().RecordContentRetry(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string>());
    }

    [Fact]
    public async Task LowConfidenceEstimated_IsFilteredToInsufficientInfo()
    {
        var client = Substitute.For<IChatClient>();
        var renderer = Substitute.For<ITemplateRenderer>();
        renderer.RenderPromptsAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<EstimationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(string, string)>(("system", "user")));
        client.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(Resp(LowConfidenceJson)));

        var service = new AiEstimationService(
            client, renderer, "v3", new EstimationResultValidator(), Substitute.For<IMetricsRecorder>(),
            maxContentRetries: 2, defaultOptions: null, provider: "test", model: "m",
            scopeFilter: new ScopeResponseFilter(lowConfidenceThreshold: 30));

        EstimationOutcome outcome = await service.ExecuteAsync(Request(), "context");

        Assert.Equal(EstimationStatus.InsufficientInfo, outcome.Result.Status);
        Assert.Empty(outcome.Result.Phases);
        Assert.Equal(0, outcome.Result.TotalCostEur);
    }

    [Fact]
    public async Task ExhaustedRetries_ThrowsIncoherent_AfterMaxPlusOneCalls()
    {
        var (service, client, _) = Build(maxContentRetries: 2);
        client.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(Resp(IncoherentJson)));

        await Assert.ThrowsAsync<IncoherentEstimationException>(() => service.ExecuteAsync(Request(), "context"));

        // attempts 0,1,2 = maxContentRetries + 1 calls before giving up
        await client.Received(3).GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>());
    }
}
