namespace CagDemo.Features.Estimation.Domain;

public interface IEstimationService
{
    Task<EstimationOutcome> ExecuteAsync(
        EstimationRequest request,
        string cacheContext,
        CancellationToken cancellationToken = default);
}
