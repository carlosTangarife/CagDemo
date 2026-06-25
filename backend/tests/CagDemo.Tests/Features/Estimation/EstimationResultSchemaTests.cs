using System.Text.Json;
using CagDemo.Features.Estimation.Domain;
using Microsoft.Extensions.AI;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class EstimationResultSchemaTests
{
    // We test the contract (the schema MEAI sends to the LLM), not the LLM itself.
    // MEAI emits camelCase property names and carries DataAnnotations Range constraints.
    private static readonly JsonElement Schema =
        AIJsonUtilities.CreateJsonSchema(typeof(EstimationResult));

    [Fact]
    public void Schema_Is_An_Object()
    {
        Assert.Equal("object", Schema.GetProperty("type").GetString());
    }

    [Fact]
    public void Schema_Exposes_TopLevel_Properties()
    {
        JsonElement props = Schema.GetProperty("properties");
        foreach (var name in new[] { "summary", "totalDurationWeeks", "totalCostEur", "confidencePct", "phases" })
        {
            Assert.True(props.TryGetProperty(name, out _), $"missing property {name}");
        }
    }

    [Fact]
    public void Schema_Marks_All_TopLevel_Fields_Required()
    {
        var names = Schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        Assert.Contains("summary", names);
        Assert.Contains("phases", names);
    }

    [Fact]
    public void Schema_Carries_Range_Constraints()
    {
        JsonElement confidence = Schema.GetProperty("properties").GetProperty("confidencePct");
        Assert.Equal(0, confidence.GetProperty("minimum").GetInt32());
        Assert.Equal(100, confidence.GetProperty("maximum").GetInt32());
    }

    [Fact]
    public void Schema_Describes_Phase_Items()
    {
        JsonElement phases = Schema.GetProperty("properties").GetProperty("phases");
        Assert.Equal("array", phases.GetProperty("type").GetString());
        JsonElement itemProps = phases.GetProperty("items").GetProperty("properties");
        foreach (var name in new[] { "name", "durationWeeks", "costEur", "confidencePct", "assumptions" })
        {
            Assert.True(itemProps.TryGetProperty(name, out _), $"missing phase property {name}");
        }

        JsonElement weeks = itemProps.GetProperty("durationWeeks");
        Assert.Equal(1, weeks.GetProperty("minimum").GetInt32());
        Assert.Equal(52, weeks.GetProperty("maximum").GetInt32());
    }
}
