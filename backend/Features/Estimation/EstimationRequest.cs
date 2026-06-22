using System.ComponentModel.DataAnnotations;

namespace CagDemo.Features.Estimation;

public enum ProjectType
{
    mobile_app,
    web_saas,
    internal_tool,
    data_pipeline
}

public enum DetailLevel
{
    summary,
    medium,
    detailed
}

public enum OutputFormat
{
    phases_table,
    line_items,
    narrative
}

public record EstimationRequest(
    [property: Required, StringLength(2000, MinimumLength = 20)] 
    string Description,
    
    [property: Required]
    ProjectType ProjectType,
    
    [property: Required]
    DetailLevel DetailLevel,
    
    [property: Required]
    OutputFormat OutputFormat
);
