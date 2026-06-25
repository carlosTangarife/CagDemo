using System.Diagnostics;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Resilience;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CagDemo.Features.Estimation.Infrastructure;

public class ProviderFailoverPipeline : IEstimationService
{
    private readonly (IEstimationService Service, string Name)[] _providers;
    private readonly ILogger<ProviderFailoverPipeline> _logger;
    private readonly IErrorClassifier _classifier;
    private readonly IBackoffStrategy _backoff;
    private readonly IMetricsRecorder _metrics;
    private readonly ActivitySource _activitySource;
    private readonly int _maxRetriesPerProvider;

    public ProviderFailoverPipeline(
        IOptions<LlmSettings> options,
        IServiceProvider sp,
        IErrorClassifier classifier,
        IBackoffStrategy backoff,
        IMetricsRecorder metrics,
        ActivitySource activitySource,
        ILogger<ProviderFailoverPipeline> logger)
    {
        _logger = logger;
        _classifier = classifier;
        _backoff = backoff;
        _metrics = metrics;
        _activitySource = activitySource;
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

    public async Task<EstimationOutcome> ExecuteAsync(
        EstimationRequest request,
        string cacheContext,
        CancellationToken cancellationToken = default)
    {
        string? previousProvider = null;

        foreach ((IEstimationService service, string name) in _providers)
        {
            cancellationToken.ThrowIfCancellationRequested();

            EstimationOutcome? outcome = await TryProviderAsync(service, name, request, cacheContext, cancellationToken);
            if (outcome is not null) { return outcome; }

            if (previousProvider is not null)
            {
                _metrics.RecordFallbackAttempt(previousProvider, name);
            }
            previousProvider = name;
        }

        throw new ServiceDegradedException(
            "The estimation service is temporarily degraded. All providers are unavailable. Please try again later.");
    }

    private async Task<EstimationOutcome?> TryProviderAsync(
        IEstimationService service,
        string name,
        EstimationRequest request,
        string cacheContext,
        CancellationToken ct)
    {
        bool skipBackoff = false;

        for (int attempt = 0; attempt <= _maxRetriesPerProvider; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            if (attempt > 0 && !skipBackoff)
            {
                TimeSpan delay = _backoff.ComputeDelay(attempt);
                _logger.LogWarning(
                    "Provider '{Provider}' retry {Attempt}/{Max} with backoff {Ms}ms",
                    name, attempt, _maxRetriesPerProvider, (int)delay.TotalMilliseconds);
                _metrics.RecordRetry(name, attempt);
                await Task.Delay(delay, ct);
            }
            else if (attempt > 0)
            {
                _logger.LogWarning(
                    "Provider '{Provider}' retry {Attempt}/{Max} immediately (timeout)",
                    name, attempt, _maxRetriesPerProvider);
                _metrics.RecordRetry(name, attempt);
            }

            skipBackoff = false;

            using Activity? activity = _activitySource.StartActivity("provider.call");
            activity?.SetTag("provider", name);
            activity?.SetTag("attempt", attempt);

            try
            {
                EstimationOutcome outcome = await service.ExecuteAsync(request, cacheContext, ct);
                activity?.SetStatus(ActivityStatusCode.Ok);
                return outcome;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (IncoherentEstimationException)
            {
                // Content/business failure after the inner content-retries. A different provider
                // won't help — the input is the likely cause (D4) — so propagate unchanged (→ 502)
                // instead of failing over or retrying.
                throw;
            }
            catch (Exception ex)
            {
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);

                ErrorStrategy strategy = _classifier.Classify(ex);

                if (strategy == ErrorStrategy.FailFast)
                {
                    _logger.LogWarning(ex, "Provider '{Provider}' auth error — skipping immediately", name);
                    _metrics.RecordProviderFailover(name);
                    _metrics.RecordLlmError(name, "auth");
                    return null;
                }

                if (strategy == ErrorStrategy.RetryDelay && attempt < _maxRetriesPerProvider)
                {
                    _metrics.RecordLlmError(name, "rate_limit");
                    continue;
                }

                if (strategy == ErrorStrategy.RetrySame && attempt < _maxRetriesPerProvider)
                {
                    _metrics.RecordLlmError(name, "timeout");
                    skipBackoff = true;
                    continue;
                }

                _metrics.RecordProviderFailover(name);
                _metrics.RecordLlmError(name, "server_error");
                _logger.LogWarning(ex, "Provider '{Provider}' failed (attempt {Attempt}) — falling back to next", name, attempt + 1);
                return null;
            }
        }

        _metrics.RecordProviderFailover(name);
        _metrics.RecordLlmError(name, "server_error");
        _logger.LogWarning("Provider '{Provider}' exhausted {Max} retries — falling back to next", name, _maxRetriesPerProvider);
        return null;
    }
}
