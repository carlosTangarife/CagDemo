namespace CagDemo.Abstractions;

public interface IEstimationService
{
    IAsyncEnumerable<EstimationUpdate> EstimateProjectStreamAsync(
        string meetingSummary,
        string cacheContext,
        CancellationToken cancellationToken = default);
}