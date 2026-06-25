using System.Diagnostics;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Features.Estimation.Infrastructure;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Resilience;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class ProviderFailoverPipelineTests
{
    private static EstimationOutcome Outcome(string provider) => new(
        new EstimationResult("ok", 10, 12_000, 80,
            [new Phase("Design", 4, 4_000, 90, ["a"]), new Phase("Build", 6, 8_000, 70, ["a"])]),
        new CallMetadata(provider, "model", 1, 1, false, 0, "stop", 0));

    private static Task<EstimationOutcome> Fail(string message) =>
        Task.FromException<EstimationOutcome>(new InvalidOperationException(message));

    private static ProviderFailoverPipeline Build(
        IServiceProvider sp,
        IErrorClassifier classifier,
        int maxRetries,
        string primary,
        string? secondary,
        IMetricsRecorder? metrics = null)
    {
        var settings = new LlmSettings
        {
            Resilience = new ResilienceSettings
            {
                PrimaryProvider = primary,
                SecondaryProvider = secondary ?? "none",
                TertiaryProvider = null,
                MaxRetriesPerProvider = maxRetries,
                InitialRetryDelayMs = 1
            }
        };

        var backoff = Substitute.For<IBackoffStrategy>(); // ComputeDelay -> TimeSpan.Zero

        return new ProviderFailoverPipeline(
            Options.Create(settings), sp, classifier, backoff,
            metrics ?? Substitute.For<IMetricsRecorder>(),
            new ActivitySource("CagDemo.Tests"),
            NullLogger<ProviderFailoverPipeline>.Instance);
    }

    private static IServiceProvider ProviderWith(params (string Name, IEstimationService Service)[] keyed)
    {
        var services = new ServiceCollection();
        foreach ((string name, IEstimationService service) in keyed)
        {
            services.AddKeyedSingleton(name, service);
        }
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task PrimarySuccess_ReturnsItsOutcome_WithoutTouchingSecondary()
    {
        var primary = Substitute.For<IEstimationService>();
        primary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Outcome("primary")));
        var secondary = Substitute.For<IEstimationService>();

        var classifier = Substitute.For<IErrorClassifier>();
        IServiceProvider sp = ProviderWith(("primary", primary), ("secondary", secondary));
        var pipeline = Build(sp, classifier, maxRetries: 2, "primary", "secondary");

        EstimationOutcome result = await pipeline.ExecuteAsync(Request(), "context");

        Assert.Equal("primary", result.Metadata.Provider);
        await secondary.DidNotReceive().ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TransientFailure_RetriesSameProvider_ThenSucceeds()
    {
        var primary = Substitute.For<IEstimationService>();
        primary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Fail("rate limit"), _ => Task.FromResult(Outcome("primary")));

        var classifier = Substitute.For<IErrorClassifier>();
        classifier.Classify(Arg.Any<Exception>()).Returns(ErrorStrategy.RetryDelay);

        IServiceProvider sp = ProviderWith(("primary", primary));
        var pipeline = Build(sp, classifier, maxRetries: 3, "primary", null);

        EstimationOutcome result = await pipeline.ExecuteAsync(Request(), "context");

        Assert.Equal("primary", result.Metadata.Provider);
        await primary.Received(2).ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AuthError_SkipsToNextProvider_Immediately()
    {
        var primary = Substitute.For<IEstimationService>();
        primary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Fail("unauthorized"));
        var secondary = Substitute.For<IEstimationService>();
        secondary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Outcome("secondary")));

        var classifier = Substitute.For<IErrorClassifier>();
        classifier.Classify(Arg.Any<Exception>()).Returns(ErrorStrategy.FailFast);

        IServiceProvider sp = ProviderWith(("primary", primary), ("secondary", secondary));
        var pipeline = Build(sp, classifier, maxRetries: 3, "primary", "secondary");

        EstimationOutcome result = await pipeline.ExecuteAsync(Request(), "context");

        Assert.Equal("secondary", result.Metadata.Provider);
        await primary.Received(1).ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await secondary.Received(1).ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProviderExhaustsRetries_ThenFallsBack()
    {
        var primary = Substitute.For<IEstimationService>();
        primary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Fail("rate limit")); // always fails
        var secondary = Substitute.For<IEstimationService>();
        secondary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Outcome("secondary")));

        var classifier = Substitute.For<IErrorClassifier>();
        classifier.Classify(Arg.Any<Exception>()).Returns(ErrorStrategy.RetryDelay);

        IServiceProvider sp = ProviderWith(("primary", primary), ("secondary", secondary));
        var pipeline = Build(sp, classifier, maxRetries: 2, "primary", "secondary");

        EstimationOutcome result = await pipeline.ExecuteAsync(Request(), "context");

        Assert.Equal("secondary", result.Metadata.Provider);
        // attempts 0,1,2 = maxRetries + 1 calls before giving up
        await primary.Received(3).ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AllProvidersFail_ThrowsServiceDegraded()
    {
        var primary = Substitute.For<IEstimationService>();
        primary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Fail("boom"));
        var secondary = Substitute.For<IEstimationService>();
        secondary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Fail("boom"));

        var classifier = Substitute.For<IErrorClassifier>();
        classifier.Classify(Arg.Any<Exception>()).Returns(ErrorStrategy.Failover);

        IServiceProvider sp = ProviderWith(("primary", primary), ("secondary", secondary));
        var pipeline = Build(sp, classifier, maxRetries: 1, "primary", "secondary");

        await Assert.ThrowsAsync<ServiceDegradedException>(
            () => pipeline.ExecuteAsync(Request(), "context"));
    }

    [Fact]
    public async Task Cancellation_PropagatesOperationCanceled()
    {
        var primary = Substitute.For<IEstimationService>();
        var classifier = Substitute.For<IErrorClassifier>();
        IServiceProvider sp = ProviderWith(("primary", primary));
        var pipeline = Build(sp, classifier, maxRetries: 1, "primary", null);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => pipeline.ExecuteAsync(Request(), "context", cts.Token));
    }

    [Fact]
    public async Task TransientRetry_RecordsRetryMetric()
    {
        var primary = Substitute.For<IEstimationService>();
        primary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Fail("rate limit"), _ => Task.FromResult(Outcome("primary")));

        var classifier = Substitute.For<IErrorClassifier>();
        classifier.Classify(Arg.Any<Exception>()).Returns(ErrorStrategy.RetryDelay);
        var metrics = Substitute.For<IMetricsRecorder>();

        IServiceProvider sp = ProviderWith(("primary", primary));
        var pipeline = Build(sp, classifier, maxRetries: 3, "primary", null, metrics);

        await pipeline.ExecuteAsync(Request(), "context");

        metrics.Received().RecordRetry("primary", Arg.Any<int>());
        metrics.Received().RecordLlmError("primary", "rate_limit");
    }

    [Fact]
    public async Task AuthError_RecordsFailoverAndAuthError()
    {
        var primary = Substitute.For<IEstimationService>();
        primary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Fail("unauthorized"));
        var secondary = Substitute.For<IEstimationService>();
        secondary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Outcome("secondary")));

        var classifier = Substitute.For<IErrorClassifier>();
        classifier.Classify(Arg.Any<Exception>()).Returns(ErrorStrategy.FailFast);
        var metrics = Substitute.For<IMetricsRecorder>();

        IServiceProvider sp = ProviderWith(("primary", primary), ("secondary", secondary));
        var pipeline = Build(sp, classifier, maxRetries: 3, "primary", "secondary", metrics);

        await pipeline.ExecuteAsync(Request(), "context");

        metrics.Received().RecordProviderFailover("primary");
        metrics.Received().RecordLlmError("primary", "auth");
    }

    [Fact]
    public async Task Fallback_WhenDestinationAlsoFails_RecordsFallbackAttempt()
    {
        // The fallback metric is recorded at the top of the next iteration, i.e. only when
        // the destination provider ALSO fails. A successful fallback returns before reaching it.
        var primary = Substitute.For<IEstimationService>();
        primary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Fail("boom"));
        var secondary = Substitute.For<IEstimationService>();
        secondary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Fail("boom"));

        var classifier = Substitute.For<IErrorClassifier>();
        classifier.Classify(Arg.Any<Exception>()).Returns(ErrorStrategy.Failover);
        var metrics = Substitute.For<IMetricsRecorder>();

        IServiceProvider sp = ProviderWith(("primary", primary), ("secondary", secondary));
        var pipeline = Build(sp, classifier, maxRetries: 1, "primary", "secondary", metrics);

        await Assert.ThrowsAsync<ServiceDegradedException>(() => pipeline.ExecuteAsync(Request(), "context"));

        metrics.Received().RecordFallbackAttempt("primary", "secondary");
        metrics.Received().RecordProviderFailover("primary");
        metrics.Received().RecordLlmError("primary", "server_error");
    }

    [Fact]
    public async Task IncoherentEstimation_Propagates_WithoutFailover()
    {
        var primary = Substitute.For<IEstimationService>();
        primary.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<EstimationOutcome>(_ => throw new IncoherentEstimationException("totals do not match"));
        var secondary = Substitute.For<IEstimationService>();

        var classifier = Substitute.For<IErrorClassifier>();
        IServiceProvider sp = ProviderWith(("primary", primary), ("secondary", secondary));
        var pipeline = Build(sp, classifier, maxRetries: 3, "primary", "secondary");

        await Assert.ThrowsAsync<IncoherentEstimationException>(() => pipeline.ExecuteAsync(Request(), "context"));

        // D4: a content/business failure is terminal — the next provider is never tried,
        // and the transport classifier is not even consulted.
        await primary.Received(1).ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await secondary.DidNotReceive().ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        classifier.DidNotReceive().Classify(Arg.Any<Exception>());
    }

    private static EstimationRequest Request() =>
        new("Build a real web application now", ProjectType.WebSaaS, DetailLevel.Medium, OutputFormat.PhasesTable);
}
