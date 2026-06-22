namespace CagDemo.Features.Estimation.Domain;

public interface IEstimationService
{
    IAsyncEnumerable<EstimationUpdate> ExecuteAsync(
        EstimationRequest request,
        string cacheContext,
        CancellationToken cancellationToken = default);
}
