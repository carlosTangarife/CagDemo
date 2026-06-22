namespace CagDemo.Features.Estimation.Domain;

public interface IPricingService
{
    decimal CalculateCost(string provider, int inputTokens, int outputTokens);
}
