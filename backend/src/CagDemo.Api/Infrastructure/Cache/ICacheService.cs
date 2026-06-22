namespace CagDemo.Infrastructure.Cache;

public interface ICacheService
{
    Task<string> GetConsolidatedCacheAsync();
}
