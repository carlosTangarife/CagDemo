using System.Collections.Concurrent;
using CagDemo.Abstractions;
using CagDemo.Features.Estimation;
using Scriban;
using Scriban.Runtime;

namespace CagDemo.Infrastructure.Templates;

public class ScribanTemplateRenderer : ITemplateRenderer
{
    private readonly string _templatesRoot;
    private readonly ConcurrentDictionary<(string Version, string Name), Template> _cache = new();
    private readonly Lazy<Task<string>> _examples;

    public ScribanTemplateRenderer(IWebHostEnvironment env)
    {
        _templatesRoot = Path.Combine(env.ContentRootPath, "Templates");
        _examples = new Lazy<Task<string>>(() => LoadExamplesAsync(env.ContentRootPath));
    }

    public async Task<(string SystemPrompt, string UserPrompt)> RenderPromptsAsync(
        string version,
        string cacheContext,
        EstimationRequest request,
        CancellationToken cancellationToken = default)
    {
        string examplesContext = await _examples.Value;
        Template systemTemplate = GetOrParseTemplate(version, "system.j2");
        Template userTemplate = GetOrParseTemplate(version, "user.j2");

        var data = new ScriptObject
        {
            ["cacheContext"] = cacheContext,
            ["description"] = request.Description,
            ["project_type"] = request.ProjectType.ToString(),
            ["detail_level"] = request.DetailLevel.ToString(),
            ["output_format"] = request.OutputFormat.ToString(),
            ["examplesContext"] = examplesContext
        };

        string systemPrompt = await systemTemplate.RenderAsync(data);
        string userPrompt = await userTemplate.RenderAsync(data);

        return (systemPrompt, userPrompt);
    }

    private static async Task<string> LoadExamplesAsync(string contentRootPath)
    {
        string examplesPath = Path.Combine(contentRootPath, "Templates", "v2", "examples.j2");
        if (!File.Exists(examplesPath))
        {
            return string.Empty;
        }

        return await File.ReadAllTextAsync(examplesPath);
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
