namespace CagDemo.Infrastructure.Ai;

public interface IPricingService
{
    decimal CalculateCost(string provider, int inputTokens, int outputTokens);
}
