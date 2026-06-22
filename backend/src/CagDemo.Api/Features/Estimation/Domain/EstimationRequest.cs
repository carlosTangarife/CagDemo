using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CagDemo.Features.Estimation.Domain;

public enum ProjectType
{
    MobileApp,
    WebSaaS,
    InternalTool,
    DataPipeline
}

public enum DetailLevel
{
    Summary,
    Medium,
    Detailed
}

public enum OutputFormat
{
    PhasesTable,
    LineItems,
    Narrative
}

public static class EstimationDefaults
{
    public const int MinDescriptionLength = 20;
    public const int MaxDescriptionLength = 2000;
}

public record EstimationRequest(
    [property: Required, StringLength(EstimationDefaults.MaxDescriptionLength, MinimumLength = EstimationDefaults.MinDescriptionLength)]
    string Description,

    [property: Required]
    ProjectType ProjectType,

    [property: Required]
    DetailLevel DetailLevel,

    [property: Required]
    OutputFormat OutputFormat
)
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public string ToCacheKey() =>
        JsonSerializer.Serialize(this, _jsonOptions);
}
