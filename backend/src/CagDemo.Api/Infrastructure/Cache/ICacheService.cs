namespace CagDemo.Infrastructure.Cache;

public interface ICacheService
{
    /// <summary>Returns all CAG reference examples concatenated into a single prompt context block.</summary>
    Task<string> GetConsolidatedCacheAsync();

    /// <summary>Returns the CAG reference examples individually (name + content), ordered by name.</summary>
    Task<IReadOnlyList<CacheFile>> GetCacheFilesAsync();
}
