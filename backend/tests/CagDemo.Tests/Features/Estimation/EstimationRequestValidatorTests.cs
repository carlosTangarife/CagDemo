using CagDemo.Features.Estimation.Application;
using CagDemo.Features.Estimation.Domain;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class EstimationRequestValidatorTests
{
    private readonly EstimationRequestValidator _validator = new();

    [Fact]
    public void Description_ShorterThanMin_IsInvalid()
    {
        var request = new EstimationRequest("short", ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.LineItems);
        var result = _validator.Validate(request);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void Description_Empty_IsInvalid()
    {
        var request = new EstimationRequest(string.Empty, ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.LineItems);
        var result = _validator.Validate(request);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void Description_ExceedsMax_IsInvalid()
    {
        var request = new EstimationRequest(new string('x', 2001), ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.LineItems);
        var result = _validator.Validate(request);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void Description_ValidLength_Passes()
    {
        var request = new EstimationRequest("Build a mobile application", ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.LineItems);
        var result = _validator.Validate(request);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void Description_AtExactMinLength_Passes()
    {
        var request = new EstimationRequest(new string('x', 20), ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.LineItems);
        var result = _validator.Validate(request);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void Description_AtExactMaxLength_Passes()
    {
        var request = new EstimationRequest(new string('x', 2000), ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.LineItems);
        var result = _validator.Validate(request);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void ErrorMessage_MatchesExpectedFormat()
    {
        var request = new EstimationRequest("short", ProjectType.MobileApp, DetailLevel.Summary, OutputFormat.LineItems);
        var result = _validator.Validate(request);
        Assert.Contains("description must be at least 20 characters", result.Errors[0].ErrorMessage);
    }
}
