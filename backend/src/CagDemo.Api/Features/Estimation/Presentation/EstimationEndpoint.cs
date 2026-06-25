using CagDemo.Features.Estimation.Application;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Framework;
using CagDemo.Infrastructure.Moderation;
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
        IInputModerator moderator,
        ILogger<EstimationEndpoint> logger,
        CancellationToken ct)
    {
        var request = body with { Description = body.Description?.Trim() ?? string.Empty };

        var requestValidation = requestValidator.Validate(request);
        if (!requestValidation.IsValid)
        {
            return Error(StatusCodes.Status400BadRequest, ApiErrorCodes.Validation, requestValidation.Errors[0].ErrorMessage);
        }

        try
        {
            // Layer 2 — input guardrail. Runs BEFORE the handler (and thus before the cache lookup),
            // so an unsafe input is never served a fast cached answer.
            await moderator.ValidateAsync(request.Description, ct);

            EstimationResponse response = await handler.HandleAsync(request, ct);
            return Results.Ok(response);
        }
        catch (InputModerationException ex)
        {
            logger.LogWarning("[Estimate] input rejected by moderation: {Code}", ex.Code);
            return Error(StatusCodes.Status400BadRequest, ex.Code, ex.Message);
        }
        catch (IncoherentEstimationException ex)
        {
            // The result deserialized fine but failed business-coherence validation — the bad data
            // came from the upstream model, not a server fault, so 502 Bad Gateway is accurate.
            return Error(StatusCodes.Status502BadGateway, ApiErrorCodes.Incoherent, ex.Message);
        }
        catch (ServiceDegradedException ex)
        {
            logger.LogWarning(ex, "[Estimate] service degraded");
            return Error(StatusCodes.Status503ServiceUnavailable, ApiErrorCodes.Degraded, ex.Message);
        }
    }

    // Uniform { error, code } payload for every failure, so the frontend branches on a stable code.
    private static IResult Error(int statusCode, string code, string message) =>
        Results.Json(new ApiError(message, code), statusCode: statusCode);
}
