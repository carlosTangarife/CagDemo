using System.Text;
using CagDemo.Abstractions;

namespace CagDemo.Services;

public class LocalFileCacheService : ICacheService
{
    private readonly string _cacheDirectory;

    public LocalFileCacheService()
    {
        _cacheDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Cache");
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

            var content = await File.ReadAllTextAsync(file);
            
            consolidatedContent.AppendLine($"--- START REFERENCE EXAMPLE ({fileName}) ---");
            consolidatedContent.AppendLine(content);
            consolidatedContent.AppendLine("--- END REFERENCE EXAMPLE ---");
            consolidatedContent.AppendLine(); // Adds a blank line separation
        }

        return consolidatedContent.ToString();
    }
}