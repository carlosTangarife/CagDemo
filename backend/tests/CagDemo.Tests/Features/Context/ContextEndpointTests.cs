using System.Text.Json;
using CagDemo.Features.Context.Presentation;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Cache;
using CagDemo.Infrastructure.Templates;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace CagDemo.Tests.Features.Context;

public class ContextEndpointTests
{
    [Fact]
    public async Task Returns_SystemPrompt_And_CacheFiles_FromServices()
    {
        var renderer = Substitute.For<ITemplateRenderer>();
        renderer.GetSystemTemplateAsync("v2", Arg.Any<CancellationToken>()).Returns("SYSTEM PROMPT BODY");

        var cache = Substitute.For<ICacheService>();
        cache.GetCacheFilesAsync().Returns(Task.FromResult<IReadOnlyList<CacheFile>>(
        [
            new CacheFile("a.md", "alpha"),
            new CacheFile("b.md", "beta")
        ]));

        IResult result = await ContextEndpoint.HandleAsync(
            Options.Create(new LlmSettings { PromptVersion = "v2" }), cache, renderer);

        var value = Assert.IsAssignableFrom<IValueHttpResult>(result);
        var response = Assert.IsType<EstimationContextResponse>(value.Value);
        Assert.Equal("SYSTEM PROMPT BODY", response.SystemPrompt);
        Assert.Equal(2, response.CacheFiles.Count);
        Assert.Equal("a.md", response.CacheFiles[0].Name);
        Assert.Equal("alpha", response.CacheFiles[0].Content);
    }

    [Fact]
    public void WireShape_SerializesTo_ExpectedCamelCaseContract()
    {
        var response = new EstimationContextResponse("prompt", [new CacheFile("a.md", "alpha")]);

        // Mirrors the app's web JSON defaults (camelCase) — locks the contract the UI depends on.
        string json = JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        Assert.Equal("prompt", root.GetProperty("systemPrompt").GetString());
        JsonElement files = root.GetProperty("cacheFiles");
        Assert.Equal("a.md", files[0].GetProperty("name").GetString());
        Assert.Equal("alpha", files[0].GetProperty("content").GetString());
    }
}
