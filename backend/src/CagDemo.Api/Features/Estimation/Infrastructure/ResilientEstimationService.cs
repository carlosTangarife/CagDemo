using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Resilience;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CagDemo.Features.Estimation.Infrastructure;

public class ResilientEstimationService : IEstimationService
{
    private readonly (IEstimationService Service, string Name)[] _providers;
    private readonly ILogger<ResilientEstimationService> _logger;
    private readonly IErrorClassifier _classifier;
    private readonly IBackoffStrategy _backoff;
    private readonly int _maxRetriesPerProvider;

    public ResilientEstimationService(
        IOptions<LlmSettings> options,
        IServiceProvider sp,
        IErrorClassifier classifier,
        IBackoffStrategy backoff,
        ILogger<ResilientEstimationService> logger)
    {
        _logger = logger;
        _classifier = classifier;
        _backoff = backoff;
        ResilienceSettings resilience = options.Value.Resilience;
        _maxRetriesPerProvider = resilience.MaxRetriesPerProvider;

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
        EstimationRequest request,
        string cacheContext,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var channel = Channel.CreateUnbounded<EstimationUpdate>();

        _ = Task.Run(
            () => ProduceAsync(request, cacheContext, channel.Writer, cancellationToken),
            cancellationToken);

        await foreach (EstimationUpdate update in channel.Reader.ReadAllAsync(cancellationToken))
        {
            yield return update;
        }
    }

    private async Task ProduceAsync(
        EstimationRequest request,
        string cacheContext,
        ChannelWriter<EstimationUpdate> writer,
        CancellationToken ct)
    {
        string? previousProvider = null;

        foreach ((IEstimationService service, string name) in _providers)
        {
            if (ct.IsCancellationRequested) { writer.TryComplete(); return; }

            bool succeeded = await TryProviderAsync(service, name, request, cacheContext, writer, ct);
            if (succeeded) { return; }

            if (previousProvider is not null)
            {
                Telemetry.FallbackAttempts.Add(1, new TagList { { "from_provider", previousProvider }, { "to_provider", name } });
            }
            previousProvider = name;
        }

        writer.TryComplete(new Domain.ServiceDegradedException(
            "The estimation service is temporarily degraded. All providers are unavailable. Please try again later."));
    }

    private async Task<bool> TryProviderAsync(
        IEstimationService service,
        string name,
        EstimationRequest request,
        string cacheContext,
        ChannelWriter<EstimationUpdate> writer,
        CancellationToken ct)
    {
        bool skipBackoff = false;

        for (int attempt = 0; attempt <= _maxRetriesPerProvider; attempt++)
        {
            if (ct.IsCancellationRequested) { writer.TryComplete(); return true; }

            if (attempt > 0 && !skipBackoff)
            {
                TimeSpan delay = _backoff.ComputeDelay(attempt);
                _logger.LogWarning(
                    "Provider '{Provider}' retry {Attempt}/{Max} with backoff {Ms}ms",
                    name, attempt, _maxRetriesPerProvider, (int)delay.TotalMilliseconds);
                Telemetry.LlmRetries.Add(1, new TagList { { "provider", name }, { "attempt", attempt } });
                await Task.Delay(delay, ct);
            }
            else if (attempt > 0)
            {
                _logger.LogWarning(
                    "Provider '{Provider}' retry {Attempt}/{Max} immediately (timeout)",
                    name, attempt, _maxRetriesPerProvider);
                Telemetry.LlmRetries.Add(1, new TagList { { "provider", name }, { "attempt", attempt } });
            }

            skipBackoff = false;

            using Activity? activity = Telemetry.ActivitySource.StartActivity("provider.call");
            activity?.SetTag("provider", name);
            activity?.SetTag("attempt", attempt);

            try
            {
                await foreach (EstimationUpdate update in service.EstimateProjectStreamAsync(request, cacheContext, ct))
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
            catch (Exception ex)
            {
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);

                ErrorStrategy strategy = _classifier.Classify(ex);

                if (strategy == ErrorStrategy.FailFast)
                {
                    _logger.LogWarning(ex, "Provider '{Provider}' auth error — skipping immediately", name);
                    Telemetry.ProviderFailovers.Add(1, new TagList { { "provider", name } });
                    Telemetry.LlmErrors.Add(1, new TagList { { "provider", name }, { "error_type", "auth" } });
                    return false;
                }

                if (strategy == ErrorStrategy.RetryDelay && attempt < _maxRetriesPerProvider)
                {
                    Telemetry.LlmErrors.Add(1, new TagList { { "provider", name }, { "error_type", "rate_limit" } });
                    continue;
                }

                if (strategy == ErrorStrategy.RetrySame && attempt < _maxRetriesPerProvider)
                {
                    Telemetry.LlmErrors.Add(1, new TagList { { "provider", name }, { "error_type", "timeout" } });
                    skipBackoff = true;
                    continue;
                }

                Telemetry.ProviderFailovers.Add(1, new TagList { { "provider", name } });
                Telemetry.LlmErrors.Add(1, new TagList { { "provider", name }, { "error_type", "server_error" } });
                _logger.LogWarning(ex, "Provider '{Provider}' failed (attempt {Attempt}) — falling back to next", name, attempt + 1);
                return false;
            }
        }

        Telemetry.ProviderFailovers.Add(1, new TagList { { "provider", name } });
        Telemetry.LlmErrors.Add(1, new TagList { { "provider", name }, { "error_type", "server_error" } });
        _logger.LogWarning("Provider '{Provider}' exhausted {Max} retries — falling back to next", name, _maxRetriesPerProvider);
        return false;
    }
}
