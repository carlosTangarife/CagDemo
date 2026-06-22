namespace CagDemo.Features.Estimation.Domain;

public interface IEstimationService
{
    IAsyncEnumerable<EstimationUpdate> EstimateProjectStreamAsync(
        EstimationRequest request,
        string cacheContext,
        CancellationToken cancellationToken = default);
}
