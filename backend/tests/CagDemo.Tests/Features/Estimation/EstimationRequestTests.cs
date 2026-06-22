using System.Text.Json;
using CagDemo.Features.Estimation.Domain;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class EstimationRequestTests
{
    [Fact]
    public void ToCacheKey_ProducesValidJson()
    {
        // Arrange
        var request = new EstimationRequest("Test description", ProjectType.MobileApp, DetailLevel.Detailed, OutputFormat.LineItems);

        // Act
        string key = request.ToCacheKey();

        // Assert
        var deserialized = JsonSerializer.Deserialize<JsonElement>(key);
        Assert.Equal("Test description", deserialized.GetProperty("Description").GetString());
        Assert.Equal("MobileApp", deserialized.GetProperty("ProjectType").GetString());
        Assert.Equal("Detailed", deserialized.GetProperty("DetailLevel").GetString());
        Assert.Equal("LineItems", deserialized.GetProperty("OutputFormat").GetString());
    }

    [Fact]
    public void ToCacheKey_SameRequest_ProducesSameHash()
    {
        // Arrange
        var a = new EstimationRequest("Build a mobile app", ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.PhasesTable);
        var b = new EstimationRequest("Build a mobile app", ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.PhasesTable);

        // Act
        string keyA = a.ToCacheKey();
        string keyB = b.ToCacheKey();

        // Assert
        Assert.Equal(keyA, keyB);
    }

    [Fact]
    public void ToCacheKey_DifferentRequests_ProducesDifferentKeys()
    {
        // Arrange
        var a = new EstimationRequest("Build a mobile app", ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.PhasesTable);
        var b = new EstimationRequest("Build a web app", ProjectType.WebSaaS, DetailLevel.Detailed, OutputFormat.Narrative);

        // Act
        string keyA = a.ToCacheKey();
        string keyB = b.ToCacheKey();

        // Assert
        Assert.NotEqual(keyA, keyB);
    }
}
