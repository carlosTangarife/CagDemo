using System.Text;
using CagDemo.Abstractions;

namespace CagDemo.Infrastructure.Cache;

public class LocalFileCacheService : ICacheService
{
    private readonly string _cacheDirectory;

    public LocalFileCacheService(IWebHostEnvironment env)
    {
        _cacheDirectory = Path.Combine(env.ContentRootPath, "Cache");
    }

    public async Task<string> GetConsolidatedCacheAsync()
    {
        if (!Directory.Exists(_cacheDirectory))
        {
            throw new DirectoryNotFoundException($"Directory not found: {_cacheDirectory}");
        }

        string[] markdownFiles = Directory.GetFiles(_cacheDirectory, "*.md");

        if (markdownFiles.Length == 0)
        {
            return string.Empty;
        }

        StringBuilder consolidatedContent = new();

        foreach (string file in markdownFiles)
        {
            string fileName = Path.GetFileName(file);
            string content = await File.ReadAllTextAsync(file);

            consolidatedContent.AppendLine($"--- START REFERENCE EXAMPLE ({fileName}) ---");
            consolidatedContent.AppendLine(content);
            consolidatedContent.AppendLine("--- END REFERENCE EXAMPLE ---");
            consolidatedContent.AppendLine();
        }

        return consolidatedContent.ToString();
    }
}
