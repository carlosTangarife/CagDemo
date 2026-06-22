using CagDemo.Features.Estimation;

namespace CagDemo.Abstractions;

public interface IEstimationService
{
    IAsyncEnumerable<EstimationUpdate> EstimateProjectStreamAsync(
        EstimationRequest request,
        string cacheContext,
        CancellationToken cancellationToken = default);
}
