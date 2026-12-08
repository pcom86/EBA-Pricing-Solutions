#nullable enable

using TenderTool.Domain.Core;

namespace TenderTool.Tests.Core;

public sealed class ModelsTests
{
    [Fact]
    public void IssueRequiresFindingDetailsAndDefaultsSeverityToError()
    {
        var issue = new Issue(
            "inputs",
            "scheme_name",
            -1,
            "Scheme name is required.");

        Assert.Equal("inputs", issue.Area);
        Assert.Equal("scheme_name", issue.Field);
        Assert.Equal(-1, issue.Index);
        Assert.Equal("Scheme name is required.", issue.Message);
        Assert.Equal("error", issue.Severity);
    }

    [Fact]
    public void IssueAcceptsWarnSeverity()
    {
        var issue = new Issue(
            "GLA",
            "nra",
            2,
            "Check the selected retirement age.",
            "warn");

        Assert.Equal("warn", issue.Severity);
    }

    [Fact]
    public void SchemeInputsDefaultsMatchPythonModel()
    {
        var inputs = new SchemeInputs();

        Assert.Equal("New Business", inputs.QuoteType);
        Assert.Equal(string.Empty, inputs.QuoteGroup);
        Assert.Equal(1, inputs.QuoteNumber);
        Assert.Equal(string.Empty, inputs.Doer);
        Assert.Equal(string.Empty, inputs.Checker);
        Assert.Equal(string.Empty, inputs.SchemeName);
        Assert.Null(inputs.EffectiveDateOfData);
        Assert.Null(inputs.CalcDate);
        Assert.Null(inputs.Commencement);
        Assert.Equal("Broker", inputs.Intermediary);
        Assert.Equal(string.Empty, inputs.Broker);
        Assert.Equal(string.Empty, inputs.ClientManager);
        Assert.Equal(string.Empty, inputs.Branch);
        Assert.False(inputs.AlexanderForbesScheme);

        Assert.Equal("South Africa", inputs.CommissionScaleCountry);
        Assert.Equal(1.0m, inputs.PctCommissionApplied);
        Assert.False(inputs.InitialCommission);
        Assert.False(inputs.CollectionCommission);
        Assert.Null(inputs.CollectionFeePctApi);
        Assert.False(inputs.IncludeVatOnCommission);
        Assert.False(inputs.NamibianStampDuty);

        Assert.Equal("Monthly", inputs.PremiumFrequency);
        Assert.Equal("Standard", inputs.FeeStructure);
        Assert.Null(inputs.GlaAnnualRandFee);
        Assert.Null(inputs.GlaAdminFeePctApi);

        Assert.Equal(string.Empty, inputs.Industry);
        Assert.Equal(string.Empty, inputs.SecondaryIndustry);
        Assert.Equal(string.Empty, inputs.Country);
        Assert.Equal("Pensionable", inputs.SalaryDefinition);
        Assert.Null(inputs.PearTgpPct);
    }

    [Fact]
    public void SchemeInputsRetainsExplicitValuesAndNullableValues()
    {
        var inputs = new SchemeInputs
        {
            QuoteType = "Renewal",
            QuoteGroup = "GAP Core",
            QuoteNumber = 3,
            Doer = "Doer",
            Checker = "Checker",
            SchemeName = "Example",
            EffectiveDateOfData = new DateOnly(2026, 1, 2),
            CalcDate = new DateOnly(2026, 2, 3),
            Commencement = new DateOnly(2026, 3, 4),
            Intermediary = "Direct",
            Broker = "Broker name",
            ClientManager = "Manager",
            Branch = "Branch name",
            AlexanderForbesScheme = true,
            CommissionScaleCountry = "Namibia",
            PctCommissionApplied = 0.85m,
            InitialCommission = true,
            CollectionCommission = true,
            CollectionFeePctApi = 0.02m,
            IncludeVatOnCommission = true,
            NamibianStampDuty = true,
            PremiumFrequency = "Annual",
            FeeStructure = "Custom",
            GlaAnnualRandFee = 12.5m,
            GlaAdminFeePctApi = 0.04m,
            Industry = "Industry",
            SecondaryIndustry = "Secondary",
            Country = "South Africa",
            SalaryDefinition = "Total Guaranteed Package",
            PearTgpPct = 0.9m,
        };

        Assert.Equal("Renewal", inputs.QuoteType);
        Assert.Equal("GAP Core", inputs.QuoteGroup);
        Assert.Equal(3, inputs.QuoteNumber);
        Assert.Equal("Doer", inputs.Doer);
        Assert.Equal("Checker", inputs.Checker);
        Assert.Equal("Example", inputs.SchemeName);
        Assert.Equal(new DateOnly(2026, 1, 2), inputs.EffectiveDateOfData);
        Assert.Equal(new DateOnly(2026, 2, 3), inputs.CalcDate);
        Assert.Equal(new DateOnly(2026, 3, 4), inputs.Commencement);
        Assert.Equal("Direct", inputs.Intermediary);
        Assert.Equal("Broker name", inputs.Broker);
        Assert.Equal("Manager", inputs.ClientManager);
        Assert.Equal("Branch name", inputs.Branch);
        Assert.True(inputs.AlexanderForbesScheme);

        Assert.Equal("Namibia", inputs.CommissionScaleCountry);
        Assert.Equal(0.85m, inputs.PctCommissionApplied);
        Assert.True(inputs.InitialCommission);
        Assert.True(inputs.CollectionCommission);
        Assert.Equal(0.02m, inputs.CollectionFeePctApi);
        Assert.True(inputs.IncludeVatOnCommission);
        Assert.True(inputs.NamibianStampDuty);

        Assert.Equal("Annual", inputs.PremiumFrequency);
        Assert.Equal("Custom", inputs.FeeStructure);
        Assert.Equal(12.5m, inputs.GlaAnnualRandFee);
        Assert.Equal(0.04m, inputs.GlaAdminFeePctApi);

        Assert.Equal("Industry", inputs.Industry);
        Assert.Equal("Secondary", inputs.SecondaryIndustry);
        Assert.Equal("South Africa", inputs.Country);
        Assert.Equal("Total Guaranteed Package", inputs.SalaryDefinition);
        Assert.Equal(0.9m, inputs.PearTgpPct);
    }
}
