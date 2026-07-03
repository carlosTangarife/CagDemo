using CagDemo.Features.Estimation.Domain;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CagDemo.Features.Estimation.Infrastructure;

/// <summary>
/// Provisions the pgvector schema once at startup (idempotent). Fails open: if Postgres is not
/// reachable at boot the app still starts — semantic lookups then fail open per the decorator —
/// so a missing L2 store never blocks the estimation endpoint.
/// </summary>
public class SemanticCacheInitializer : IHostedService
{
    private readonly ISemanticCacheStore _store;
    private readonly ILogger<SemanticCacheInitializer> _logger;

    public SemanticCacheInitializer(ISemanticCacheStore store, ILogger<SemanticCacheInitializer> logger)
    {
        _store = store;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _store.InitializeAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[SemanticCache] schema provisioning failed at startup — L2 will fail open until the store is reachable");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
