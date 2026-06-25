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

// Input validation lives in EstimationRequestValidator (FluentValidation) — the single source of
// truth. The record stays a pure data shape with no DataAnnotations.
public record EstimationRequest(
    string Description,
    ProjectType ProjectType,
    DetailLevel DetailLevel,
    OutputFormat OutputFormat
);
