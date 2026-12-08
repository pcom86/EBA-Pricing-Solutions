#nullable enable

using System.Collections.Generic;
using System.Linq;
using TenderTool.Domain.Quotes;

namespace TenderTool.Domain.Orb;

public sealed class OrbProductDetail : IBenefitValue
{
    public string? BenefitStructure { get; set; }

    public string? RandOrMultiple { get; set; }

    public decimal? MaxTotalFlexCover { get; set; }

    public decimal? MaxOnJoining { get; set; }

    public decimal? MaxAtAnniversary { get; set; }

    public decimal? MaxLifeEvent { get; set; }

    public string? AgeDefinition { get; set; }

    public int? SpecifiedDateDay { get; set; }

    public string? SpecifiedDateMonth { get; set; }

    public decimal? IncrementsOffered { get; set; }

    public string? CoreCoverApplicable1 { get; set; }

    public string? SeparateCoreOrbCombination1 { get; set; }

    public List<OrbAgeBand> AgeBands { get; set; } = [];

    public string? FlexibleIncrementsAllowed { get; set; }

    public decimal? MaxLevelChange { get; set; }

    public string? TotalInsuredEohDisplayBasedOn { get; set; }

    public decimal? MaxVoluntaryFlex { get; set; }

    public string? CoreCoverApplicable2 { get; set; }

    public string? SeparateCoreOrbCombination2 { get; set; }

    public List<OrbFlexCategory> FlexCategories { get; set; } =
    [
        new() { Label = "A" },
        new() { Label = "B" },
        new() { Label = "C" },
        new() { Label = "D" }
    ];

    public IBenefitValue Copy() =>
        new OrbProductDetail
        {
            BenefitStructure = BenefitStructure,
            RandOrMultiple = RandOrMultiple,
            MaxTotalFlexCover = MaxTotalFlexCover,
            MaxOnJoining = MaxOnJoining,
            MaxAtAnniversary = MaxAtAnniversary,
            MaxLifeEvent = MaxLifeEvent,
            AgeDefinition = AgeDefinition,
            SpecifiedDateDay = SpecifiedDateDay,
            SpecifiedDateMonth = SpecifiedDateMonth,
            IncrementsOffered = IncrementsOffered,
            CoreCoverApplicable1 = CoreCoverApplicable1,
            SeparateCoreOrbCombination1 = SeparateCoreOrbCombination1,
            AgeBands = AgeBands.Select(band =>
                new OrbAgeBand { StartAge = band.StartAge }).ToList(),
            FlexibleIncrementsAllowed = FlexibleIncrementsAllowed,
            MaxLevelChange = MaxLevelChange,
            TotalInsuredEohDisplayBasedOn = TotalInsuredEohDisplayBasedOn,
            MaxVoluntaryFlex = MaxVoluntaryFlex,
            CoreCoverApplicable2 = CoreCoverApplicable2,
            SeparateCoreOrbCombination2 = SeparateCoreOrbCombination2,
            FlexCategories = FlexCategories.Select(category =>
                new OrbFlexCategory
                {
                    Label = category.Label,
                    Multiple = category.Multiple
                }).ToList()
        };
}
