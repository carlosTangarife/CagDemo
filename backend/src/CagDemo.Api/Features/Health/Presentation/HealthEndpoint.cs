using CagDemo.Framework;

namespace CagDemo.Features.Health.Presentation;

public class HealthEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "healthy" }))
           .WithName("GetHealth")
           .WithTags("Health")
           .Produces(200);
    }
}
