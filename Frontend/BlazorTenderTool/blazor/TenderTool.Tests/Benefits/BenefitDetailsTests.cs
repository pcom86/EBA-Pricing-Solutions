#nullable enable

using TenderTool.Domain.Benefits;
using TenderTool.Domain.Orb;
using TenderTool.Tests.Rules;

namespace TenderTool.Tests.Benefits;

public sealed class BenefitDetailsTests
{
    [Fact]
    public void DropdownOptionsMatchSourceValuesAndOrder()
    {
        var options = new BenefitDetailOptions(ChoiceReferenceFixture.MasterData());
        Assert.Equal(
            [
                "Own Occ, Any Empl",
                "Own Occ, Own Empl",
                "Alt Occ, Any Empl",
                "Alt Occ, Own Empl",
                "Any Occ, Any Empl"
            ],
            options.DisabilityTypes);
        Assert.Equal(
            ["Alt Occ, Any Empl", "Any Occ, Any Empl"],
            options.ExtendedDisabilityTypes);
        Assert.Equal(
            [
                "6 months",
                "9 months",
                "12 months",
                "15 months",
                "18 months",
                "21 months",
                "24 months"
            ],
            options.InitialPeriods);
        Assert.Equal(["No", "Yes"], options.YesNo);
        Assert.Equal(
            ["N/A", "Same For All", "As Per Data"],
            options.WaiverPctSpecified);
        Assert.Equal(
            ["As Per Member Data", "Nominal Amount"],
            options.PaymentTypes);
        Assert.Equal(
            ["Same as Core", "Indemnify", "Other"],
            options.EscalationTypes);
        Assert.Equal([12, 24], options.HccPaymentPeriods);
    }

    [Fact]
    public void GipTipBenefitUsesSourceDefaults()
    {
        var benefit = new GipTipBenefit();

        Assert.Equal("", benefit.CategoryName);
        Assert.Equal("Own Occ, Any Empl", benefit.Initial.DisabilityType);
        Assert.Equal("24 months", benefit.Initial.InitialPeriod);
        Assert.Equal("No", benefit.Initial.WaiverIncluded);
        Assert.Equal(300000m, benefit.Initial.OverallMaximum);
        Assert.Equal(0m, benefit.Initial.PlusAdditionalPct);
        Assert.Equal(0m, benefit.Initial.PlusAdditionalThreshold);
        Assert.Equal(
            [
                (0.75m, 99999999m),
                (0m, 0m),
                (0m, 0m),
                (0m, 0m)
            ],
            benefit.Initial.Layers
                .Select(layer => (layer.Pct, layer.Threshold))
                .ToArray());
        Assert.Equal("Alt Occ, Any Empl", benefit.Extended.DisabilityType);
        Assert.Equal("N/A", benefit.WaiverPctSpecified);
        Assert.Equal(0m, benefit.EmployerWaiver);
        Assert.Equal(0m, benefit.EmployeeWaiver);
        Assert.Equal("No", benefit.Hcc.Include);
        Assert.Equal(12, benefit.Hcc.PaymentPeriodMonths);
        Assert.Equal("Nominal Amount", benefit.Hcc.PaymentType);
        Assert.Equal(0m, benefit.Hcc.NominalAmount);
        Assert.Equal("Same as Core", benefit.Hcc.EscalationType);
        Assert.Equal(0m, benefit.Hcc.EscalationPct);
    }

    [Fact]
    public void ExtFcBenefitUsesSourceDefaults()
    {
        var benefit = new ExtFcBenefit();

        Assert.Equal("", benefit.CategoryName);
        Assert.Equal("No", benefit.ExtOtherFamSelected);
        Assert.Equal("Yes", benefit.ExtParentsSelected);
        Assert.Null(benefit.ProportionMales);
        Assert.Null(benefit.AverageAnnualSalary);
        Assert.Equal("No", benefit.ExtendedParentDistAvailable);
        Assert.Equal("No", benefit.ExtendedFamilyDistAvailable);
        Assert.Equal(
            [(30, 64, 10000m), (65, 74, 10000m), (75, 100, 10000m)],
            benefit.ParentBands
                .Select(band => (band.StartAge, band.EndAge, band.Cover))
                .ToArray());
        Assert.Equal(
            [
                (0, 5, 2500m),
                (6, 13, 10000m),
                (14, 21, 10000m),
                (22, 45, 10000m),
                (46, 64, 20000m),
                (65, 74, 20000m),
                (75, 100, 20000m)
            ],
            benefit.FamilyBands
                .Select(band => (band.StartAge, band.EndAge, band.Cover))
                .ToArray());
    }

    [Fact]
    public void NewDetailMapsSupportedCodesAndPreservesCaseSensitiveLookup()
    {
        Assert.IsType<GipTipBenefit>(BenefitDetailFactory.NewDetail("GIP"));
        Assert.IsType<GipTipBenefit>(BenefitDetailFactory.NewDetail("TIP"));
        Assert.IsType<ExtFcBenefit>(
            BenefitDetailFactory.NewDetail("Extended Family Cover"));
        Assert.IsType<OrbProductDetail>(BenefitDetailFactory.NewDetail("GLA"));
        Assert.IsType<OrbProductDetail>(BenefitDetailFactory.NewDetail("LSDB"));
        Assert.IsType<OrbProductDetail>(BenefitDetailFactory.NewDetail("CI"));
        Assert.Null(BenefitDetailFactory.NewDetail("gip"));
        Assert.Null(BenefitDetailFactory.NewDetail("unknown"));
        Assert.Null(BenefitDetailFactory.NewDetail(null));

        Assert.Equal(
            ["A", "B", "C", "D"],
            Assert.IsType<OrbProductDetail>(
                BenefitDetailFactory.NewDetail("GLA"))
                .FlexCategories
                .Select(category => category.Label));
    }

    [Fact]
    public void DefaultModelsAndCopiesOwnIndependentNestedValues()
    {
        var first = new GipTipBenefit();
        var second = new GipTipBenefit();
        var firstCopy = (GipTipBenefit)first.Copy();
        var firstExtFc = new ExtFcBenefit();
        var secondExtFc = new ExtFcBenefit();
        var firstOrb = new OrbProductDetail();
        var secondOrb = new OrbProductDetail();

        Assert.NotSame(first.Initial, first.Extended);
        Assert.NotSame(first.Initial.Layers, first.Extended.Layers);
        Assert.NotSame(
            first.Initial.Layers[0],
            first.Initial.Layers[1]);
        Assert.NotSame(first.Initial, second.Initial);
        Assert.NotSame(first.Initial.Layers, second.Initial.Layers);
        Assert.NotSame(first.Hcc, second.Hcc);
        Assert.NotSame(firstCopy.Initial, first.Initial);
        Assert.NotSame(firstCopy.Initial.Layers, first.Initial.Layers);
        Assert.NotSame(firstCopy.Initial.Layers[0], first.Initial.Layers[0]);
        Assert.NotSame(firstExtFc.ParentBands, secondExtFc.ParentBands);
        Assert.NotSame(firstExtFc.ParentBands[0], secondExtFc.ParentBands[0]);
        Assert.NotSame(firstExtFc.FamilyBands, secondExtFc.FamilyBands);
        Assert.NotSame(firstOrb.AgeBands, secondOrb.AgeBands);
        Assert.NotSame(firstOrb.FlexCategories, secondOrb.FlexCategories);
        Assert.NotSame(
            firstOrb.FlexCategories[0],
            secondOrb.FlexCategories[0]);
    }
}
