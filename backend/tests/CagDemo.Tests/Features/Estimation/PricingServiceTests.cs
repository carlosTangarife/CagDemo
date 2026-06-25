using CagDemo.Features.Estimation.Application;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Infrastructure.Ai;
using Microsoft.Extensions.Options;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class PricingServiceTests
{
    private static IPricingService BuildService()
    {
        var settings = new LlmSettings
        {
            Gemini = new ProviderSettings { PricePerMillionInputTokens = 0.30m, PricePerMillionOutputTokens = 2.50m },
            OpenAI = new ProviderSettings { PricePerMillionInputTokens = 0.15m, PricePerMillionOutputTokens = 0.60m },
            Anthropic = new ProviderSettings { PricePerMillionInputTokens = 3.00m, PricePerMillionOutputTokens = 15.00m },
            LmStudio =
            [
                new LmStudioProviderSettings { Name = "llama3", PricePerMillionInputTokens = 0m, PricePerMillionOutputTokens = 0m }
            ]
        };

        return new PricingService(Options.Create(settings));
    }

    [Fact]
    public void KnownProvider_ComputesExpectedUsdCost()
    {
        IPricingService pricing = BuildService();

        // 1M input * 0.30 + 1M output * 2.50, divided by 1M = 2.80
        decimal cost = pricing.CalculateCost("gemini", 1_000_000, 1_000_000);

        Assert.Equal(2.80m, cost);
    }

    [Fact]
    public void KnownProvider_PartialTokens_ComputesFractionalCost()
    {
        IPricingService pricing = BuildService();

        // (2000 * 0.15 + 1000 * 0.60) / 1_000_000 = 900 / 1_000_000 = 0.0009
        decimal cost = pricing.CalculateCost("openai", 2_000, 1_000);

        Assert.Equal(0.0009m, cost);
    }

    [Fact]
    public void UnknownProvider_ReturnsZero()
    {
        IPricingService pricing = BuildService();

        decimal cost = pricing.CalculateCost("mistral", 1_000_000, 1_000_000);

        Assert.Equal(0m, cost);
    }

    [Fact]
    public void LmStudioEntry_WithZeroRates_ReturnsZero()
    {
        IPricingService pricing = BuildService();

        decimal cost = pricing.CalculateCost("llama3", 1_000_000, 1_000_000);

        Assert.Equal(0m, cost);
    }

    [Theory]
    [InlineData("GEMINI")]
    [InlineData("Gemini")]
    [InlineData("gEmInI")]
    public void ProviderLookup_IsCaseInsensitive(string provider)
    {
        IPricingService pricing = BuildService();

        decimal cost = pricing.CalculateCost(provider, 1_000_000, 1_000_000);

        Assert.Equal(2.80m, cost);
    }
}
