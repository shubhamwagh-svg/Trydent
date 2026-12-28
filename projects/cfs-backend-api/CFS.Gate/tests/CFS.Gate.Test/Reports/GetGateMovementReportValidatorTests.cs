using CFS.Gate.Application.Reports.Query;
using Xunit;

namespace CFS.Gate.Test.Reports;

public sealed class GetGateMovementReportValidatorTests
{
    private readonly GetGateMovementReportValidator _validator = new();

    [Fact]
    public void ValidQuery_PassesValidation()
    {
        var query = new GetGateMovementReportQuery(
            VisitNumber: "VIS-12345",
            Status: "IN_YARD",
            EventType: "GATE_IN",
            Page: 1,
            PageSize: 20);

        var result = _validator.Validate(query);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void InvalidPage_FailsValidation()
    {
        var query = new GetGateMovementReportQuery(Page: 0);

        var result = _validator.Validate(query);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(query.Page));
    }

    [Fact]
    public void InvalidPageSize_FailsValidation()
    {
        var query = new GetGateMovementReportQuery(PageSize: 500);

        var result = _validator.Validate(query);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(query.PageSize));
    }

    [Fact]
    public void InvalidStatus_FailsValidation()
    {
        var query = new GetGateMovementReportQuery(Status: "INVALID_STATUS");

        var result = _validator.Validate(query);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(query.Status));
    }
}
