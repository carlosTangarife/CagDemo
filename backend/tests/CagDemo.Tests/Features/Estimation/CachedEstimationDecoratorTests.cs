using System.Text;
using System.Text.Json;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Features.Estimation.Infrastructure;
using CagDemo.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class CachedEstimationDecoratorTests
{
    private static EstimationResult Result() => new(
        Summary: "cached",
        TotalDurationWeeks: 10,
        TotalCostEur: 12_000,
        ConfidencePct: 80,
        Phases: [new Phase("Design", 4, 4_000, 90, ["a"]), new Phase("Build", 6, 8_000, 70, ["a"])]);

    private static EstimationRequest Request() =>
        new("Build a real web application now", ProjectType.WebSaaS, DetailLevel.Medium, OutputFormat.PhasesTable);

    private static CachedEstimationDecorator BuildDecorator(IEstimationService inner, IDistributedCache cache) =>
        new(inner, cache, ttlSeconds: 60, NullLogger<CachedEstimationDecorator>.Instance, Substitute.For<IMetricsRecorder>(), "fingerprint");

    [Fact]
    public async Task CacheHit_Returns_Deserialized_Without_Calling_Inner()
    {
        var inner = Substitute.For<IEstimationService>();
        var cache = Substitute.For<IDistributedCache>();
        byte[] cached = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(Result()));
        cache.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(cached);

        var decorator = BuildDecorator(inner, cache);
        EstimationOutcome outcome = await decorator.ExecuteAsync(Request(), "context");

        Assert.True(outcome.Metadata.FromCache);
        Assert.Equal("cached", outcome.Result.Summary);
        await inner.DidNotReceive().ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CacheMiss_Calls_Inner_And_Caches_Serialized_Result()
    {
        var inner = Substitute.For<IEstimationService>();
        inner.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new EstimationOutcome(Result(), new CallMetadata("openai", "m", 1, 1, false, 0, "stop", 0)));
        var cache = Substitute.For<IDistributedCache>();
        cache.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((byte[]?)null);

        var decorator = BuildDecorator(inner, cache);
        EstimationOutcome outcome = await decorator.ExecuteAsync(Request(), "context");

        Assert.False(outcome.Metadata.FromCache);
        await inner.Received(1).ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await cache.Received(1).SetAsync(
            Arg.Any<string>(),
            Arg.Is<byte[]>(b => Encoding.UTF8.GetString(b).Contains("cached")),
            Arg.Any<DistributedCacheEntryOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IncoherentResult_From_Inner_Is_Never_Cached()
    {
        // Validation now lives inside the inner service, which throws on incoherent output instead
        // of returning it. The decorator must propagate and write nothing to Redis.
        var inner = Substitute.For<IEstimationService>();
        inner.ExecuteAsync(Arg.Any<EstimationRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<EstimationOutcome>(_ => throw new IncoherentEstimationException("totals do not match"));
        var cache = Substitute.For<IDistributedCache>();
        cache.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((byte[]?)null);

        var decorator = BuildDecorator(inner, cache);

        await Assert.ThrowsAsync<IncoherentEstimationException>(() => decorator.ExecuteAsync(Request(), "context"));

        await cache.DidNotReceive().SetAsync(
            Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<DistributedCacheEntryOptions>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void SerializeRequest_ProducesValidJson_WithEnumsAsStrings()
    {
        var request = new EstimationRequest("Test description", ProjectType.MobileApp, DetailLevel.Detailed, OutputFormat.LineItems);

        string json = CachedEstimationDecorator.SerializeRequest(request);

        var deserialized = JsonSerializer.Deserialize<JsonElement>(json);
        Assert.Equal("Test description", deserialized.GetProperty("Description").GetString());
        Assert.Equal("MobileApp", deserialized.GetProperty("ProjectType").GetString());
        Assert.Equal("Detailed", deserialized.GetProperty("DetailLevel").GetString());
        Assert.Equal("LineItems", deserialized.GetProperty("OutputFormat").GetString());
    }

    [Fact]
    public void SerializeRequest_SameRequest_ProducesSameString()
    {
        var a = new EstimationRequest("Build a mobile app", ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.PhasesTable);
        var b = new EstimationRequest("Build a mobile app", ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.PhasesTable);

        Assert.Equal(CachedEstimationDecorator.SerializeRequest(a), CachedEstimationDecorator.SerializeRequest(b));
    }

    [Fact]
    public void SerializeRequest_DifferentRequests_ProduceDifferentStrings()
    {
        var a = new EstimationRequest("Build a mobile app", ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.PhasesTable);
        var b = new EstimationRequest("Build a web app", ProjectType.WebSaaS, DetailLevel.Detailed, OutputFormat.Narrative);

        Assert.NotEqual(CachedEstimationDecorator.SerializeRequest(a), CachedEstimationDecorator.SerializeRequest(b));
    }
}
