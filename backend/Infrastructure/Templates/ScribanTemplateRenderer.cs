using System.Collections.Concurrent;
using CagDemo.Abstractions;
using Scriban;
using Scriban.Runtime;

namespace CagDemo.Infrastructure.Templates;

public class ScribanTemplateRenderer : ITemplateRenderer
{
    private readonly string _templatesRoot;
    private readonly ConcurrentDictionary<(string Version, string Name), Template> _cache = new();

    public ScribanTemplateRenderer(IWebHostEnvironment env)
    {
        _templatesRoot = Path.Combine(env.ContentRootPath, "Templates");
    }

    public async Task<(string SystemPrompt, string UserPrompt)> RenderPromptsAsync(
        string version,
        string cacheContext,
        string meetingSummary,
        CancellationToken cancellationToken = default)
    {
        Template systemTemplate = GetOrParseTemplate(version, "system.j2");
        Template userTemplate = GetOrParseTemplate(version, "user.j2");

        var data = new ScriptObject
        {
            ["cacheContext"] = cacheContext,
            ["meetingSummary"] = meetingSummary
        };

        string systemPrompt = await systemTemplate.RenderAsync(data);
        string userPrompt = await userTemplate.RenderAsync(data);

        return (systemPrompt, userPrompt);
    }

    private Template GetOrParseTemplate(string version, string fileName)
    {
        return _cache.GetOrAdd((version, fileName), key =>
        {
            string path = Path.Combine(_templatesRoot, key.Version, key.Name);

            if (!File.Exists(path))
            {
                throw new FileNotFoundException(
                    $"Template not found at: {path}. Ensure Templates/{key.Version}/{key.Name} exists and is copied to output.");
            }

            string content = File.ReadAllText(path);
            return Template.Parse(content);
        });
    }
}
