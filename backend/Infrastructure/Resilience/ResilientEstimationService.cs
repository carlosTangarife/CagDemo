using System.Runtime.CompilerServices;
using System.Threading.Channels;
using CagDemo.Abstractions;
using CagDemo.Infrastructure.Ai;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CagDemo.Infrastructure.Resilience;

public class ResilientEstimationService : IEstimationService
{
    private readonly IEstimationService _primary;
    private readonly IEstimationService? _secondary;
    private readonly IEstimationService? _tertiary;

    public ResilientEstimationService(IOptions<LlmSettings> options, IServiceProvider sp)
    {
        ResilienceSettings resilience = options.Value.Resilience;
        _primary = sp.GetKeyedService<IEstimationService>(resilience.PrimaryProvider)
            ?? throw new InvalidOperationException(
                $"Primary LLM provider '{resilience.PrimaryProvider}' is not registered. " +
                $"Ensure it is enabled and has a valid ApiKey in the Llm configuration section.");
        _secondary = sp.GetKeyedService<IEstimationService>(resilience.SecondaryProvider);
        _tertiary = resilience.TertiaryProvider is not null
            ? sp.GetKeyedService<IEstimationService>(resilience.TertiaryProvider)
            : null;
    }

    public async IAsyncEnumerable<string> EstimateProjectStreamAsync(
        string meetingSummary,
        string cacheContext,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var channel = Channel.CreateUnbounded<string>();

        _ = Task.Run(
            () => ProduceAsync(meetingSummary, cacheContext, channel.Writer, cancellationToken),
            cancellationToken);

        await foreach (string chunk in channel.Reader.ReadAllAsync(cancellationToken))
        {
            yield return chunk;
        }
    }

    private async Task ProduceAsync(
        string meetingSummary,
        string cacheContext,
        ChannelWriter<string> writer,
        CancellationToken ct)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (ct.IsCancellationRequested)
            {
                writer.TryComplete();
                return;
            }

            try
            {
                await foreach (string chunk in _primary.EstimateProjectStreamAsync(meetingSummary, cacheContext, ct))
                {
                    await writer.WriteAsync(chunk, ct);
                }
                writer.TryComplete();
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                writer.TryComplete();
                return;
            }
            catch { }
        }

        if (_secondary is not null && !ct.IsCancellationRequested)
        {
            try
            {
                await foreach (string chunk in _secondary.EstimateProjectStreamAsync(meetingSummary, cacheContext, ct))
                {
                    await writer.WriteAsync(chunk, ct);
                }
                writer.TryComplete();
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                writer.TryComplete();
                return;
            }
            catch { }
        }

        if (_tertiary is not null && !ct.IsCancellationRequested)
        {
            try
            {
                await foreach (string chunk in _tertiary.EstimateProjectStreamAsync(meetingSummary, cacheContext, ct))
                {
                    await writer.WriteAsync(chunk, ct);
                }
                writer.TryComplete();
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                writer.TryComplete();
                return;
            }
            catch { }
        }

        writer.TryComplete(new ServiceDegradedException(
            "The estimation service is temporarily degraded. All providers are unavailable. Please try again later."));
    }
}
