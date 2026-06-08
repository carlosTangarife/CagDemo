namespace CagDemo.Abstractions;

public interface IEstimationService
{
    Task<string> EstimateProjectAsync(string meetingSummary, string cacheContext);
}