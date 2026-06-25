using CagDemo.Features.Estimation.Application;
using CagDemo.Features.Estimation.Domain;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class EstimationResultValidatorTests
{
    private readonly EstimationResultValidator _validator = new();

    private static EstimationResult Coherent() => new(
        Summary: "Test",
        TotalDurationWeeks: 10,
        TotalCostEur: 12_000,
        ConfidencePct: 80,
        Phases:
        [
            new Phase("Design", 4, 4_000, 90, ["assumption"]),
            new Phase("Build", 6, 8_000, 70, ["assumption"])
        ]);

    [Fact]
    public void TotalCost_Must_Match_Sum_Of_Phases()
    {
        var result = Coherent() with { TotalCostEur = 10_000 }; // phases sum 12_000 -> >5% off
        var validation = _validator.Validate(result);
        Assert.False(validation.IsValid);
    }

    [Fact]
    public void TotalWeeks_Outside_Tolerance_Is_Invalid()
    {
        var result = Coherent() with { TotalDurationWeeks = 13 }; // phases sum 10, diff 3 > 1
        var validation = _validator.Validate(result);
        Assert.False(validation.IsValid);
    }

    [Fact]
    public void TotalCost_Zero_With_NonZero_Phases_Is_Invalid()
    {
        var result = Coherent() with { TotalCostEur = 0 }; // phases sum 12_000 != 0
        var validation = _validator.Validate(result);
        Assert.False(validation.IsValid);
    }

    [Fact]
    public void Coherent_Result_Is_Valid()
    {
        var validation = _validator.Validate(Coherent());
        Assert.True(validation.IsValid);
    }

    [Fact]
    public void Weeks_Within_OneWeek_Tolerance_Is_Valid()
    {
        var result = Coherent() with { TotalDurationWeeks = 11 }; // phases sum 10, diff 1 <= 1
        var validation = _validator.Validate(result);
        Assert.True(validation.IsValid);
    }

    [Fact]
    public void Cost_Within_FivePercent_Tolerance_Is_Valid()
    {
        var result = Coherent() with { TotalCostEur = 12_500 }; // phases sum 12_000, ~4.2% off
        var validation = _validator.Validate(result);
        Assert.True(validation.IsValid);
    }

    [Fact]
    public void Phase_With_Invalid_Confidence_Is_Invalid()
    {
        var result = Coherent() with
        {
            Phases = [new Phase("Design", 4, 4_000, 150, ["assumption"]), new Phase("Build", 6, 8_000, 70, ["assumption"])]
        };
        var validation = _validator.Validate(result);
        Assert.False(validation.IsValid);
    }

    private static EstimationResult Declined(EstimationStatus status) => new(
        Summary: "Out of scope: not a software project",
        TotalDurationWeeks: 0,
        TotalCostEur: 0,
        ConfidencePct: 0,
        Phases: [])
    { Status = status };

    [Theory]
    [InlineData(EstimationStatus.OutOfScope)]
    [InlineData(EstimationStatus.InsufficientInfo)]
    public void Declined_With_Empty_Phases_And_Zero_Totals_Is_Valid(EstimationStatus status)
    {
        var validation = _validator.Validate(Declined(status));
        Assert.True(validation.IsValid);
    }

    [Fact]
    public void Estimated_With_Empty_Phases_Is_Invalid()
    {
        var result = Coherent() with { Phases = [], TotalDurationWeeks = 0, TotalCostEur = 0 };
        var validation = _validator.Validate(result);
        Assert.False(validation.IsValid);
    }

    [Fact]
    public void Declined_With_Phases_Is_Invalid()
    {
        var result = Declined(EstimationStatus.OutOfScope) with
        {
            Phases = [new Phase("Design", 4, 4_000, 90, ["assumption"])]
        };
        var validation = _validator.Validate(result);
        Assert.False(validation.IsValid);
    }

    [Fact]
    public void Declined_With_NonZero_Totals_Is_Invalid()
    {
        var result = Declined(EstimationStatus.OutOfScope) with { TotalDurationWeeks = 5, TotalCostEur = 5_000 };
        var validation = _validator.Validate(result);
        Assert.False(validation.IsValid);
    }

    [Fact]
    public void Declined_With_Empty_Summary_Is_Invalid()
    {
        var result = Declined(EstimationStatus.OutOfScope) with { Summary = "" };
        var validation = _validator.Validate(result);
        Assert.False(validation.IsValid);
    }
}
