using System.ClientModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using CagDemo.Abstractions;
using CagDemo.Infrastructure.Ai;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CagDemo.Infrastructure.Resilience;

public class ResilientEstimationService : IEstimationService
{
    private readonly (IEstimationService Service, string Name)[] _providers;
    private readonly ILogger<ResilientEstimationService> _logger;
    private readonly int _maxRetriesPerProvider;
    private readonly int _initialRetryDelayMs;

    public ResilientEstimationService(
        IOptions<LlmSettings> options,
        IServiceProvider sp,
        ILogger<ResilientEstimationService> logger)
    {
        _logger = logger;
        ResilienceSettings resilience = options.Value.Resilience;
        _maxRetriesPerProvider = resilience.MaxRetriesPerProvider;
        _initialRetryDelayMs = resilience.InitialRetryDelayMs;

        IEstimationService primary = sp.GetKeyedService<IEstimationService>(resilience.PrimaryProvider)
            ?? throw new InvalidOperationException(
                $"Primary LLM provider '{resilience.PrimaryProvider}' is not registered. " +
                $"Ensure it is enabled and has a valid ApiKey in the Llm configuration section.");

        var providers = new List<(IEstimationService, string)> { (primary, resilience.PrimaryProvider) };

        IEstimationService? secondary = sp.GetKeyedService<IEstimationService>(resilience.SecondaryProvider);
        if (secondary is not null) { providers.Add((secondary, resilience.SecondaryProvider)); }

        if (resilience.TertiaryProvider is not null)
        {
            IEstimationService? tertiary = sp.GetKeyedService<IEstimationService>(resilience.TertiaryProvider);
            if (tertiary is not null) { providers.Add((tertiary, resilience.TertiaryProvider)); }
        }

        _providers = [.. providers];
    }

    public async IAsyncEnumerable<EstimationUpdate> EstimateProjectStreamAsync(
        string meetingSummary,
        string cacheContext,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var channel = Channel.CreateUnbounded<EstimationUpdate>();

        _ = Task.Run(
            () => ProduceAsync(meetingSummary, cacheContext, channel.Writer, cancellationToken),
            cancellationToken);

        await foreach (EstimationUpdate update in channel.Reader.ReadAllAsync(cancellationToken))
        {
            yield return update;
        }
    }

    private async Task ProduceAsync(
        string meetingSummary,
        string cacheContext,
        ChannelWriter<EstimationUpdate> writer,
        CancellationToken ct)
    {
        foreach ((IEstimationService service, string name) in _providers)
        {
            if (ct.IsCancellationRequested) { writer.TryComplete(); return; }

            bool succeeded = await TryProviderAsync(service, name, meetingSummary, cacheContext, writer, ct);
            if (succeeded) { return; }
        }

        writer.TryComplete(new ServiceDegradedException(
            "The estimation service is temporarily degraded. All providers are unavailable. Please try again later."));
    }

    private async Task<bool> TryProviderAsync(
        IEstimationService service,
        string name,
        string meetingSummary,
        string cacheContext,
        ChannelWriter<EstimationUpdate> writer,
        CancellationToken ct)
    {
        for (int attempt = 0; attempt <= _maxRetriesPerProvider; attempt++)
        {
            if (ct.IsCancellationRequested) { writer.TryComplete(); return true; }

            if (attempt > 0)
            {
                TimeSpan delay = ComputeBackoffDelay(attempt);
                _logger.LogWarning(
                    "Provider '{Provider}' rate-limited — retry {Attempt}/{Max} in {Ms}ms",
                    name, attempt, _maxRetriesPerProvider, (int)delay.TotalMilliseconds);
                Telemetry.LlmRetries.Add(1, new TagList { { "provider", name } });
                await Task.Delay(delay, ct);
            }

            using Activity? activity = Telemetry.ActivitySource.StartActivity("provider.call");
            activity?.SetTag("provider", name);
            activity?.SetTag("attempt", attempt);

            try
            {
                await foreach (EstimationUpdate update in service.EstimateProjectStreamAsync(meetingSummary, cacheContext, ct))
                {
                    await writer.WriteAsync(update, ct);
                }
                activity?.SetStatus(ActivityStatusCode.Ok);
                writer.TryComplete();
                return true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                writer.TryComplete();
                return true;
            }
            catch (Exception ex) when (IsRateLimit(ex) && attempt < _maxRetriesPerProvider)
            {
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            }
            catch (Exception ex)
            {
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
                Telemetry.ProviderFailovers.Add(1, new TagList { { "provider", name } });
                _logger.LogWarning(ex, "Provider '{Provider}' failed (attempt {Attempt}) — falling back to next", name, attempt + 1);
                return false;
            }
        }

        Telemetry.ProviderFailovers.Add(1, new TagList { { "provider", name } });
        _logger.LogWarning("Provider '{Provider}' exhausted {Max} retries — falling back to next", name, _maxRetriesPerProvider);
        return false;
    }

    private TimeSpan ComputeBackoffDelay(int attempt)
    {
        double baseMs = _initialRetryDelayMs * Math.Pow(2, attempt - 1);
        double jitter = Random.Shared.NextDouble() * 0.4 - 0.2;
        return TimeSpan.FromMilliseconds(baseMs * (1 + jitter));
    }

    private static bool IsRateLimit(Exception ex)
    {
        if (ex is ClientResultException { Status: 429 }) { return true; }
        if (ex.InnerException is ClientResultException { Status: 429 }) { return true; }
        return ex.Message.Contains("429", StringComparison.Ordinal)
            || ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase)
            || ex.Message.Contains("quota exceeded", StringComparison.OrdinalIgnoreCase);
    }
}
