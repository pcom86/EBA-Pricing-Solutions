#nullable enable

using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Quotes;

namespace TenderTool.Infrastructure.Persistence;

internal sealed class StateBenefitMapper
{
    public List<StateDocument.BenefitEntryDocument> ToDocuments(BenefitPortfolio benefits)
    {
        var entries = new List<StateDocument.BenefitEntryDocument>();
        foreach (var productCode in benefits.ProductCodes)
        {
            foreach (var categoryId in CategoryIds())
            {
                AddEntry(entries, benefits.GetBenefitCell(productCode, categoryId), productCode, categoryId, false);
                AddEntry(entries, benefits.GetBenefitDetail(productCode, categoryId), productCode, categoryId, true);
            }
        }

        return entries;
    }

    public void Restore(
        BenefitPortfolio benefits,
        IEnumerable<StateDocument.BenefitEntryDocument> entries)
    {
        foreach (var entry in entries)
        {
            var value = FromDocument(entry.Value);
            var categoryId = new CategoryId(entry.CategoryId);
            if (entry.IsDetail)
            {
                benefits.SetBenefitDetail(entry.ProductCode, categoryId, value);
            }
            else
            {
                benefits.SetBenefitCell(entry.ProductCode, categoryId, value);
            }
        }
    }

    private static void AddEntry(
        List<StateDocument.BenefitEntryDocument> entries,
        IBenefitValue? value,
        string productCode,
        CategoryId categoryId,
        bool isDetail)
    {
        if (value is not null)
        {
            entries.Add(new StateDocument.BenefitEntryDocument
            {
                ProductCode = productCode,
                CategoryId = categoryId.Value,
                Value = ToDocument(value),
                IsDetail = isDetail
            });
        }
    }

    private static StateDocument.BenefitValueDocument ToDocument(IBenefitValue value) =>
        value switch
        {
            GipTipBenefit gipTip => ToDocument(gipTip),
            ExtFcBenefit extendedFamily => ToDocument(extendedFamily),
            OrbProductDetail orb => ToDocument(orb),
            _ => throw new InvalidDataException(
                $"state_persistence: unsupported benefit value '{value.GetType().Name}'.")
        };

    private static IBenefitValue FromDocument(StateDocument.BenefitValueDocument document) =>
        document.Kind switch
        {
            StateDocument.BenefitKind.GipTip => FromGipTip(document),
            StateDocument.BenefitKind.ExtendedFamily => FromExtendedFamily(document),
            StateDocument.BenefitKind.Orb => FromOrb(document),
            _ => throw new InvalidDataException("state_persistence: benefit value kind is unsupported.")
        };

    private static StateDocument.BenefitValueDocument ToDocument(GipTipBenefit value) =>
        new()
        {
            Kind = StateDocument.BenefitKind.GipTip,
            CategoryName = value.CategoryName,
            Initial = ToDocument(value.Initial),
            Extended = ToDocument(value.Extended),
            WaiverPctSpecified = value.WaiverPctSpecified,
            EmployerWaiver = value.EmployerWaiver,
            EmployeeWaiver = value.EmployeeWaiver,
            Hcc = ToDocument(value.Hcc)
        };

    private static StateDocument.BenefitValueDocument ToDocument(ExtFcBenefit value) =>
        new()
        {
            Kind = StateDocument.BenefitKind.ExtendedFamily,
            CategoryName = value.CategoryName,
            ExtOtherFamSelected = value.ExtOtherFamSelected,
            ExtParentsSelected = value.ExtParentsSelected,
            ProportionMales = value.ProportionMales,
            AverageAnnualSalary = value.AverageAnnualSalary,
            ExtendedParentDistAvailable = value.ExtendedParentDistAvailable,
            ExtendedFamilyDistAvailable = value.ExtendedFamilyDistAvailable,
            ParentBands = value.ParentBands.Select(ToDocument).ToList(),
            FamilyBands = value.FamilyBands.Select(ToDocument).ToList()
        };

    private static StateDocument.BenefitValueDocument ToDocument(OrbProductDetail value) =>
        new()
        {
            Kind = StateDocument.BenefitKind.Orb,
            BenefitStructure = value.BenefitStructure,
            RandOrMultiple = value.RandOrMultiple,
            MaxTotalFlexCover = value.MaxTotalFlexCover,
            MaxOnJoining = value.MaxOnJoining,
            MaxAtAnniversary = value.MaxAtAnniversary,
            MaxLifeEvent = value.MaxLifeEvent,
            AgeDefinition = value.AgeDefinition,
            SpecifiedDateDay = value.SpecifiedDateDay,
            SpecifiedDateMonth = value.SpecifiedDateMonth,
            IncrementsOffered = value.IncrementsOffered,
            CoreCoverApplicable1 = value.CoreCoverApplicable1,
            SeparateCoreOrbCombination1 = value.SeparateCoreOrbCombination1,
            OrbAgeBands = value.AgeBands.Select(band =>
                new StateDocument.OrbAgeBandDocument { StartAge = band.StartAge }).ToList(),
            FlexibleIncrementsAllowed = value.FlexibleIncrementsAllowed,
            MaxLevelChange = value.MaxLevelChange,
            TotalInsuredEohDisplayBasedOn = value.TotalInsuredEohDisplayBasedOn,
            MaxVoluntaryFlex = value.MaxVoluntaryFlex,
            CoreCoverApplicable2 = value.CoreCoverApplicable2,
            SeparateCoreOrbCombination2 = value.SeparateCoreOrbCombination2,
            FlexCategories = value.FlexCategories.Select(category =>
                new StateDocument.OrbFlexCategoryDocument
                {
                    Label = category.Label,
                    Multiple = category.Multiple
                }).ToList()
        };

    private static StateDocument.PeriodDocument ToDocument(PeriodDef value) =>
        new()
        {
            DisabilityType = value.DisabilityType,
            InitialPeriod = value.InitialPeriod,
            WaiverIncluded = value.WaiverIncluded,
            Layers = value.Layers.Select(layer =>
                new StateDocument.BenefitLayerDocument
                {
                    Pct = layer.Pct,
                    Threshold = layer.Threshold
                }).ToList(),
            PlusAdditionalPct = value.PlusAdditionalPct,
            PlusAdditionalThreshold = value.PlusAdditionalThreshold,
            OverallMaximum = value.OverallMaximum
        };

    private static StateDocument.HccDocument ToDocument(HccWaiver value) =>
        new()
        {
            Include = value.Include,
            PaymentPeriodMonths = value.PaymentPeriodMonths,
            PaymentType = value.PaymentType,
            NominalAmount = value.NominalAmount,
            EscalationType = value.EscalationType,
            EscalationPct = value.EscalationPct
        };

    private static StateDocument.AgeBandDocument ToDocument(AgeBand value) =>
        new()
        {
            StartAge = value.StartAge,
            EndAge = value.EndAge,
            Cover = value.Cover
        };

    private static GipTipBenefit FromGipTip(StateDocument.BenefitValueDocument value) =>
        new()
        {
            CategoryName = value.CategoryName,
            Initial = FromDocument(value.Initial),
            Extended = FromDocument(value.Extended),
            WaiverPctSpecified = value.WaiverPctSpecified,
            EmployerWaiver = value.EmployerWaiver,
            EmployeeWaiver = value.EmployeeWaiver,
            Hcc = FromDocument(value.Hcc)
        };

    private static ExtFcBenefit FromExtendedFamily(StateDocument.BenefitValueDocument value) =>
        new()
        {
            CategoryName = value.CategoryName,
            ExtOtherFamSelected = value.ExtOtherFamSelected,
            ExtParentsSelected = value.ExtParentsSelected,
            ProportionMales = value.ProportionMales,
            AverageAnnualSalary = value.AverageAnnualSalary,
            ExtendedParentDistAvailable = value.ExtendedParentDistAvailable,
            ExtendedFamilyDistAvailable = value.ExtendedFamilyDistAvailable,
            ParentBands = value.ParentBands.Select(FromDocument).ToList(),
            FamilyBands = value.FamilyBands.Select(FromDocument).ToList()
        };

    private static OrbProductDetail FromOrb(StateDocument.BenefitValueDocument value) =>
        new()
        {
            BenefitStructure = value.BenefitStructure,
            RandOrMultiple = value.RandOrMultiple,
            MaxTotalFlexCover = value.MaxTotalFlexCover,
            MaxOnJoining = value.MaxOnJoining,
            MaxAtAnniversary = value.MaxAtAnniversary,
            MaxLifeEvent = value.MaxLifeEvent,
            AgeDefinition = value.AgeDefinition,
            SpecifiedDateDay = value.SpecifiedDateDay,
            SpecifiedDateMonth = value.SpecifiedDateMonth,
            IncrementsOffered = value.IncrementsOffered,
            CoreCoverApplicable1 = value.CoreCoverApplicable1,
            SeparateCoreOrbCombination1 = value.SeparateCoreOrbCombination1,
            AgeBands = value.OrbAgeBands.Select(band => new OrbAgeBand
                { StartAge = band.StartAge }).ToList(),
            FlexibleIncrementsAllowed = value.FlexibleIncrementsAllowed,
            MaxLevelChange = value.MaxLevelChange,
            TotalInsuredEohDisplayBasedOn = value.TotalInsuredEohDisplayBasedOn,
            MaxVoluntaryFlex = value.MaxVoluntaryFlex,
            CoreCoverApplicable2 = value.CoreCoverApplicable2,
            SeparateCoreOrbCombination2 = value.SeparateCoreOrbCombination2,
            FlexCategories = value.FlexCategories.Select(category => new OrbFlexCategory
                { Label = category.Label, Multiple = category.Multiple }).ToList()
        };

    private static PeriodDef FromDocument(StateDocument.PeriodDocument value) =>
        new()
        {
            DisabilityType = value.DisabilityType,
            InitialPeriod = value.InitialPeriod,
            WaiverIncluded = value.WaiverIncluded,
            Layers = value.Layers.Select(layer => new BenefitLayer
                { Pct = layer.Pct, Threshold = layer.Threshold }).ToList(),
            PlusAdditionalPct = value.PlusAdditionalPct,
            PlusAdditionalThreshold = value.PlusAdditionalThreshold,
            OverallMaximum = value.OverallMaximum
        };

    private static HccWaiver FromDocument(StateDocument.HccDocument value) =>
        new()
        {
            Include = value.Include,
            PaymentPeriodMonths = value.PaymentPeriodMonths,
            PaymentType = value.PaymentType,
            NominalAmount = value.NominalAmount,
            EscalationType = value.EscalationType,
            EscalationPct = value.EscalationPct
        };

    private static AgeBand FromDocument(StateDocument.AgeBandDocument value) =>
        new()
        {
            StartAge = value.StartAge,
            EndAge = value.EndAge,
            Cover = value.Cover
        };

    private static IEnumerable<CategoryId> CategoryIds() =>
        Enumerable.Range(CategoryId.FirstCode, CategoryId.MaximumCount)
            .Select(value => new CategoryId(value));
}
