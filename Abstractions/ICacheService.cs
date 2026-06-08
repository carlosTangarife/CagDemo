namespace CagDemo.Abstractions;

public interface ICacheService
{
    Task<string> GetConsolidatedCacheAsync();
}   