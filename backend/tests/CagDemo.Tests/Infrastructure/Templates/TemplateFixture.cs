using CagDemo.Infrastructure.Templates;
using Microsoft.AspNetCore.Hosting;
using NSubstitute;

namespace CagDemo.Tests.Infrastructure.Templates;

public sealed class TemplateFixture : IDisposable
{
    public string RootPath { get; }
    public ScribanTemplateRenderer Renderer { get; }

    public TemplateFixture()
    {
        RootPath = Path.Combine(Path.GetTempPath(), "CagDemoTests", Guid.NewGuid().ToString());
        string v2Dir = Path.Combine(RootPath, "Templates", "v2");
        Directory.CreateDirectory(v2Dir);

        File.WriteAllText(Path.Combine(v2Dir, "system.j2"),
            """
            System prompt with cache [{{ cacheContext }}]
            {% if project_type == "mobile_app" %}mobile application development{% end %}
            {% if project_type == "web_saas" %}web SaaS development{% end %}
            {% if project_type == "internal_tool" %}internal tool development{% end %}
            {% if project_type == "data_pipeline" %}data pipeline and analytics{% end %}
            Level: {{ detail_level }}
            {% if detail_level == "summary" %}5-7 major work items{% end %}
            {% if detail_level == "medium" %}8-15 tasks covering major milestones{% end %}
            {% if detail_level == "detailed" %}15+ granular tasks{% end %}
            Format: {{ output_format }}
            {% if output_format == "phases_table" %}clearly marked phases{% end %}
            {% if output_format == "line_items" %}single flat table{% end %}
            {% if output_format == "narrative" %}prose form with embedded tables{% end %}
            Examples: [{{ examplesContext }}]
            """);

        File.WriteAllText(Path.Combine(v2Dir, "user.j2"),
            """
            User message: {{ description }}
            """);

        File.WriteAllText(Path.Combine(v2Dir, "examples.j2"),
            """
            ## Example 1
            Task A | 10h | 625 EUR
            """);

        var env = Substitute.For<IWebHostEnvironment>();
        env.ContentRootPath.Returns(RootPath);

        Renderer = new ScribanTemplateRenderer(env);
    }

    public void Dispose()
    {
        if (Directory.Exists(RootPath))
        {
            Directory.Delete(RootPath, recursive: true);
        }
    }
}
