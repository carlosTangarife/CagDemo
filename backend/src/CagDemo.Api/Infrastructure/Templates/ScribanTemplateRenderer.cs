using System.Collections.Concurrent;
using CagDemo.Features.Estimation.Domain;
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
        EstimationRequest request,
        CancellationToken cancellationToken = default)
    {
        string examplesContext = await LoadExamplesAsync(version, cancellationToken);
        Template systemTemplate = GetOrParseTemplate(version, "system.j2");
        Template userTemplate = GetOrParseTemplate(version, "user.j2");

        var data = new ScriptObject
        {
            ["cacheContext"] = cacheContext,
            ["description"] = request.Description,
            ["project_type"] = ToSnakeCase(request.ProjectType.ToString()),
            ["detail_level"] = ToSnakeCase(request.DetailLevel.ToString()),
            ["output_format"] = ToSnakeCase(request.OutputFormat.ToString()),
            ["examplesContext"] = examplesContext
        };

        string systemPrompt = await systemTemplate.RenderAsync(data);
        string userPrompt = await userTemplate.RenderAsync(data);

        return (systemPrompt, userPrompt);
    }

    public async Task<string> GetSystemTemplateAsync(string version, CancellationToken cancellationToken = default)
    {
        string path = Path.Combine(_templatesRoot, version, "system.j2");
        if (!File.Exists(path))
        {
            return string.Empty;
        }

        return await File.ReadAllTextAsync(path, cancellationToken);
    }

    private async Task<string> LoadExamplesAsync(string version, CancellationToken ct)
    {
        string path = Path.Combine(_templatesRoot, version, "examples.j2");
        if (!File.Exists(path))
        {
            return string.Empty;
        }

        return await File.ReadAllTextAsync(path, ct);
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

    internal static string ToSnakeCase(string pascalCase)
    {
        return string.Concat(
            pascalCase.Select((c, i) =>
                i > 0 && i < pascalCase.Length - 1 && char.IsUpper(c)
                && (char.IsLower(pascalCase[i - 1])
                    || char.IsLower(pascalCase[i + 1]))
                    ? "_" + char.ToLowerInvariant(c)
                    : char.ToLowerInvariant(c).ToString()));
    }
}
