#nullable enable

using TenderTool.Domain.Quotes;

namespace TenderTool.Domain.Benefits;

public sealed record ExtFcBenefit : IBenefitValue
{
    public string CategoryName { get; set; } = "";
    public string ExtOtherFamSelected { get; set; } = "No";
    public string ExtParentsSelected { get; set; } = "Yes";
    public decimal? ProportionMales { get; set; }
    public decimal? AverageAnnualSalary { get; set; }
    public string ExtendedParentDistAvailable { get; set; } = "No";
    public string ExtendedFamilyDistAvailable { get; set; } = "No";
    public List<AgeBand> ParentBands { get; set; } = CreateDefaultParentBands();
    public List<AgeBand> FamilyBands { get; set; } = CreateDefaultFamilyBands();

    public IBenefitValue Copy() =>
        this with
        {
            ParentBands = ParentBands.Select(band => band with { }).ToList(),
            FamilyBands = FamilyBands.Select(band => band with { }).ToList()
        };

    private static List<AgeBand> CreateDefaultParentBands() =>
    [
        new() { StartAge = 30, EndAge = 64, Cover = 10000m },
        new() { StartAge = 65, EndAge = 74, Cover = 10000m },
        new() { StartAge = 75, EndAge = 100, Cover = 10000m }
    ];

    private static List<AgeBand> CreateDefaultFamilyBands() =>
    [
        new() { StartAge = 0, EndAge = 5, Cover = 2500m },
        new() { StartAge = 6, EndAge = 13, Cover = 10000m },
        new() { StartAge = 14, EndAge = 21, Cover = 10000m },
        new() { StartAge = 22, EndAge = 45, Cover = 10000m },
        new() { StartAge = 46, EndAge = 64, Cover = 20000m },
        new() { StartAge = 65, EndAge = 74, Cover = 20000m },
        new() { StartAge = 75, EndAge = 100, Cover = 20000m }
    ];
}
