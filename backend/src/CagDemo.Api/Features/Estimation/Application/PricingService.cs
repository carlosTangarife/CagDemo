using CagDemo.Features.Estimation.Domain;
using CagDemo.Infrastructure.Ai;
using Microsoft.Extensions.Options;

namespace CagDemo.Features.Estimation.Application;

public class PricingService : IPricingService
{
    private readonly Dictionary<string, (decimal Input, decimal Output)> _pricing;

    public PricingService(IOptions<LlmSettings> options)
    {
        LlmSettings settings = options.Value;

        _pricing = new Dictionary<string, (decimal, decimal)>(StringComparer.OrdinalIgnoreCase)
        {
            ["gemini"]    = (settings.Gemini.PricePerMillionInputTokens, settings.Gemini.PricePerMillionOutputTokens),
            ["openai"]    = (settings.OpenAI.PricePerMillionInputTokens, settings.OpenAI.PricePerMillionOutputTokens),
            ["anthropic"] = (settings.Anthropic.PricePerMillionInputTokens, settings.Anthropic.PricePerMillionOutputTokens),
        };

        foreach (LmStudioProviderSettings entry in settings.LmStudio)
        {
            if (!string.IsNullOrWhiteSpace(entry.Name))
            {
                _pricing[entry.Name] = (entry.PricePerMillionInputTokens, entry.PricePerMillionOutputTokens);
            }
        }
    }

    public decimal CalculateCost(string provider, int inputTokens, int outputTokens)
    {
        if (_pricing.TryGetValue(provider, out (decimal Input, decimal Output) rates))
        {
            return (inputTokens * rates.Input + outputTokens * rates.Output) / 1_000_000m;
        }

        return 0;
    }
}
