using CagDemo.Infrastructure.Templates;
using Xunit;

namespace CagDemo.Tests.Infrastructure.Templates;

public partial class ScribanTemplateRendererTests
{
    public static TheoryData<string, string> SnakeCaseCases =>
        new()
        {
            { "MobileApp", "mobile_app" },
            { "WebSaaS", "web_saas" },
            { "DataPipeline", "data_pipeline" },
            { "InternalTool", "internal_tool" },
            { "PhasesTable", "phases_table" },
            { "LineItems", "line_items" },
            { "Narrative", "narrative" },
            { "Summary", "summary" },
            { "Medium", "medium" },
            { "Detailed", "detailed" },
        };

    [Theory]
    [MemberData(nameof(SnakeCaseCases))]
    public void ToSnakeCase_ConvertsPascalCase(string input, string expected)
    {
        // Arrange

        // Act
        string result = ScribanTemplateRenderer.ToSnakeCase(input);

        // Assert
        Assert.Equal(expected, result);
    }
}
