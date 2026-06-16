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

    public ResilientEstimationService(
        IOptions<LlmSettings> options,
        IServiceProvider sp,
        ILogger<ResilientEstimationService> logger)
    {
        _logger = logger;
        ResilienceSettings resilience = options.Value.Resilience;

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
            if (ct.IsCancellationRequested)
            {
                writer.TryComplete();
                return;
            }

            using Activity? activity = Telemetry.ActivitySource.StartActivity("provider.call");
            activity?.SetTag("provider", name);

            try
            {
                await foreach (EstimationUpdate update in service.EstimateProjectStreamAsync(meetingSummary, cacheContext, ct))
                {
                    await writer.WriteAsync(update, ct);
                }
                activity?.SetStatus(ActivityStatusCode.Ok);
                writer.TryComplete();
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                writer.TryComplete();
                return;
            }
            catch (Exception ex)
            {
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
                Telemetry.ProviderFailovers.Add(1, new TagList { { "provider", name } });
                _logger.LogWarning(ex, "Provider '{Provider}' failed — falling back to next", name);
            }
        }

        writer.TryComplete(new ServiceDegradedException(
            "The estimation service is temporarily degraded. All providers are unavailable. Please try again later."));
    }
}
