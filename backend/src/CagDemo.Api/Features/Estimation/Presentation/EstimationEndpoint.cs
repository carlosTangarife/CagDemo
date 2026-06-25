using CagDemo.Features.Estimation.Application;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Framework;
using FluentValidation;

namespace CagDemo.Features.Estimation.Presentation;

public class EstimationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/estimate", HandleAsync)
           .WithName("Estimate")
           .WithSummary("Generates a typed AI-powered software project estimation using CAG")
           .WithTags("Estimation")
           .Accepts<EstimationRequest>("application/json")
           .Produces<EstimationResponse>(200)
           .ProducesProblem(400)
           .ProducesProblem(502)
           .ProducesProblem(503);
    }

    internal static async Task<IResult> HandleAsync(
        EstimationRequest body,
        EstimationHandler handler,
        IValidator<EstimationRequest> requestValidator,
        ILogger<EstimationEndpoint> logger,
        CancellationToken ct)
    {
        var request = body with { Description = body.Description?.Trim() ?? string.Empty };

        var requestValidation = requestValidator.Validate(request);
        if (!requestValidation.IsValid)
        {
            return Results.BadRequest(new { error = requestValidation.Errors[0].ErrorMessage });
        }

        try
        {
            EstimationResponse response = await handler.HandleAsync(request, ct);
            return Results.Ok(response);
        }
        catch (IncoherentEstimationException ex)
        {
            // The result deserialized fine but failed business-coherence validation — the bad data
            // came from the upstream model, not a server fault, so 502 Bad Gateway is accurate.
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway);
        }
        catch (ServiceDegradedException ex)
        {
            logger.LogWarning(ex, "[Estimate] service degraded");
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}
