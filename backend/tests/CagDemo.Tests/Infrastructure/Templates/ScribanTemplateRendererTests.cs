using CagDemo.Features.Estimation.Domain;
using Xunit;

namespace CagDemo.Tests.Infrastructure.Templates;

public partial class ScribanTemplateRendererTests : IClassFixture<TemplateFixture>
{
    private readonly TemplateFixture _fixture;

    public ScribanTemplateRendererTests(TemplateFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task RenderPromptsAsync_IncludesCacheContext()
    {
        // Arrange
        var request = new EstimationRequest("Test description", ProjectType.WebSaaS, DetailLevel.Medium, OutputFormat.PhasesTable);

        // Act
        var (systemPrompt, _) = await _fixture.Renderer.RenderPromptsAsync("v2", "CACHE_DATA", request);

        // Assert
        Assert.Contains("CACHE_DATA", systemPrompt);
    }

    [Theory]
    [InlineData(ProjectType.MobileApp, "mobile application development")]
    [InlineData(ProjectType.WebSaaS, "web SaaS development")]
    [InlineData(ProjectType.InternalTool, "internal tool development")]
    [InlineData(ProjectType.DataPipeline, "data pipeline and analytics")]
    public async Task RenderPromptsAsync_ProjectTypeConditional(ProjectType type, string expected)
    {
        // Arrange
        var request = new EstimationRequest("Test", type, DetailLevel.Medium, OutputFormat.PhasesTable);

        // Act
        var (systemPrompt, _) = await _fixture.Renderer.RenderPromptsAsync("v2", "", request);

        // Assert
        Assert.Contains(expected, systemPrompt, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(DetailLevel.Summary, "5-7 major work items")]
    [InlineData(DetailLevel.Medium, "8-15 tasks covering major milestones")]
    [InlineData(DetailLevel.Detailed, "15+ granular tasks")]
    public async Task RenderPromptsAsync_DetailLevelConditional(DetailLevel level, string expected)
    {
        // Arrange
        var request = new EstimationRequest("Test", ProjectType.WebSaaS, level, OutputFormat.PhasesTable);

        // Act
        var (systemPrompt, _) = await _fixture.Renderer.RenderPromptsAsync("v2", "", request);

        // Assert
        Assert.Contains(expected, systemPrompt, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(OutputFormat.PhasesTable, "clearly marked phases")]
    [InlineData(OutputFormat.LineItems, "single flat table")]
    [InlineData(OutputFormat.Narrative, "prose form with embedded tables")]
    public async Task RenderPromptsAsync_OutputFormatConditional(OutputFormat format, string expected)
    {
        // Arrange
        var request = new EstimationRequest("Test", ProjectType.WebSaaS, DetailLevel.Medium, format);

        // Act
        var (systemPrompt, _) = await _fixture.Renderer.RenderPromptsAsync("v2", "", request);

        // Assert
        Assert.Contains(expected, systemPrompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RenderPromptsAsync_UserPromptContainsDescription()
    {
        // Arrange
        var request = new EstimationRequest("My custom project description", ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.Narrative);

        // Act
        var (_, userPrompt) = await _fixture.Renderer.RenderPromptsAsync("v2", "", request);

        // Assert
        Assert.Contains("My custom project description", userPrompt);
    }

    [Fact]
    public async Task RenderPromptsAsync_IncludesExamplesContext()
    {
        // Arrange
        var request = new EstimationRequest("Test", ProjectType.WebSaaS, DetailLevel.Medium, OutputFormat.PhasesTable);

        // Act
        var (systemPrompt, _) = await _fixture.Renderer.RenderPromptsAsync("v2", "", request);

        // Assert
        Assert.Contains("Example 1", systemPrompt);
    }

    [Fact]
    public async Task RenderPromptsAsync_MissingExamples_DoesNotThrow()
    {
        // Arrange
        string version = "v2";
        string examplesPath = Path.Combine(_fixture.RootPath, "Templates", version, "examples.j2");
        string backup = await File.ReadAllTextAsync(examplesPath);
        File.Delete(examplesPath);
        var request = new EstimationRequest("Test", ProjectType.WebSaaS, DetailLevel.Medium, OutputFormat.PhasesTable);

        // Act
        var (systemPrompt, _) = await _fixture.Renderer.RenderPromptsAsync(version, "", request);

        // Assert
        Assert.DoesNotContain("Example 1", systemPrompt);

        // Restore for subsequent tests
        await File.WriteAllTextAsync(examplesPath, backup);
    }

    [Fact]
    public async Task RenderPromptsAsync_IncludesProjectTypeInUserPrompt()
    {
        // Arrange
        var request = new EstimationRequest("Test", ProjectType.WebSaaS, DetailLevel.Medium, OutputFormat.PhasesTable);

        // Act
        var (_, userPrompt) = await _fixture.Renderer.RenderPromptsAsync("v2", "", request);

        // Assert
        Assert.Contains("User message: Test", userPrompt);
    }
}
