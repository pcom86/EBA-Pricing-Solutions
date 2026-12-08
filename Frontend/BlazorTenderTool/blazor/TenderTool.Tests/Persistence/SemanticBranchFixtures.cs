#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Persistence;

internal static class SemanticBranchFixtures
{
    public static AppState Create(int count)
    {
        var state = new AppState();
        state.Summary = new JsonObject
        {
            ["client"] = new JsonObject { ["name"] = "Synthetic", ["unknown_extension"] = "retained" },
            ["values"] = new JsonArray(null, "", 0, false, new JsonObject { ["nested"] = "value" })
        };
        var quote = state.ActiveQuote;
        quote.PremiumRefund.Enabled = true;
        quote.PremiumRefund.SharePct = 0.375m;
        for (var index = 0; index < count; index++)
        {
            var category = state.AddCategory($"Category {index}")!.Id;
            quote.Benefits.SetBenefitDetail("GIP", category, Income(index));
            quote.Benefits.SetBenefitCell("TIP", category, Income(index + 3));
            quote.Benefits.SetBenefitDetail("Extended Family Cover", category, Family(index));
            quote.Benefits.SetBenefitDetail("GLA", category, Orb(index));
            quote.Members.SetSheetRows($"Synthetic sheet {index}", [Row(index), Row(index + 2)]);
        }
        return state;
    }

    private static GipTipBenefit Income(int index) => new()
    {
        CategoryName = $"Income {index}", WaiverPctSpecified = "Yes",
        EmployerWaiver = index + 0.125m, EmployeeWaiver = 0m,
        Initial = Period(index), Extended = Period(index + 1),
        Hcc = new HccWaiver
        {
            Include = "Yes", PaymentPeriodMonths = 24, PaymentType = "Nominal Amount",
            NominalAmount = index + 1250m, EscalationType = "Fixed", EscalationPct = 0.05m
        }
    };

    private static PeriodDef Period(int index) => new()
    {
        DisabilityType = "Own Occ, Any Empl", InitialPeriod = "24 months", WaiverIncluded = "Yes",
        Layers = [new() { Pct = 0.25m + index / 100m, Threshold = 1000m + index },
            new() { Pct = 0.5m, Threshold = 2500m + index }],
        PlusAdditionalPct = 0.125m, PlusAdditionalThreshold = 5000m, OverallMaximum = 9000m
    };

    private static ExtFcBenefit Family(int index) => new()
    {
        CategoryName = $"Family {index}", ExtParentsSelected = "Yes", ExtOtherFamSelected = "No",
        ProportionMales = 0.45m, AverageAnnualSalary = 90000m + index,
        ExtendedParentDistAvailable = "Yes", ExtendedFamilyDistAvailable = "No",
        ParentBands = [new() { StartAge = 30, EndAge = 49, Cover = 1200m + index },
            new() { StartAge = 50, EndAge = 70, Cover = 800m + index }],
        FamilyBands = [new() { StartAge = 5, EndAge = 20, Cover = 500m + index }]
    };

    private static OrbProductDetail Orb(int index) => new()
    {
        BenefitStructure = "Optional Insurance with Flex Options", RandOrMultiple = "Multiple",
        MaxTotalFlexCover = 5m, MaxOnJoining = 4m, MaxAtAnniversary = 3m, MaxLifeEvent = 2m,
        AgeDefinition = "Specified Date", SpecifiedDateDay = 15, SpecifiedDateMonth = "March",
        IncrementsOffered = 1.5m, CoreCoverApplicable1 = "Yes", SeparateCoreOrbCombination1 = "No",
        AgeBands = [new() { StartAge = 25m }, new() { StartAge = 35m + index }],
        FlexibleIncrementsAllowed = "No", MaxLevelChange = 2m, MaxVoluntaryFlex = 1.25m,
        TotalInsuredEohDisplayBasedOn = "Core", CoreCoverApplicable2 = "No",
        SeparateCoreOrbCombination2 = "Yes",
        FlexCategories = [new() { Label = "A", Multiple = 0m }, new() { Label = "B", Multiple = index + 1.25m }]
    };

    private static MemberRow Row(int index) => new()
    {
        Name = $"Synthetic {index}", MemberId = $"ID-{index}", Gender = "F", Dob = "1980-01-02",
        Salary = 12345.625 + index, Status = "A", DateOfDisability = "2024-01-02",
        GlaCat = 1000, FcCat = 1000, GipCat = 1000, TipCat = 1000, MaritalStatus = "Single",
        DobFlag = "Allow", SalFlag = "Investigate", MasterFlag = "Synthetic", Comment = $"Comment {index}",
        MemberRowId = $"row-{index}", SourceRowNumber = index + 1, RowOrigin = "manual_entry",
        ParentMemberRowId = $"parent-{index}", CategoryFlag = 1000, Nra = 65,
        HccWaiver = "Yes", WaiverPct = 0.125,
        Computed = new JsonObject { ["synthetic_calculation"] = index }
    };
}
