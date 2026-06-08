namespace CagDemo.Abstractions;

public interface IEstimationService
{
    IAsyncEnumerable<string> EstimateProjectStreamAsync(string meetingSummary, string cacheContext);
}