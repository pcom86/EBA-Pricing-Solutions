#nullable enable

using TenderTool.Domain.Quotes;

namespace TenderTool.Domain.Benefits;

public sealed record GipTipBenefit : IBenefitValue
{
    public string CategoryName { get; set; } = "";
    public PeriodDef Initial { get; set; } = new();
    public PeriodDef Extended { get; set; } =
        new() { DisabilityType = "Alt Occ, Any Empl" };
    public string WaiverPctSpecified { get; set; } = "N/A";
    public decimal? EmployerWaiver { get; set; } = 0m;
    public decimal? EmployeeWaiver { get; set; } = 0m;
    public HccWaiver Hcc { get; set; } = new();

    public IBenefitValue Copy() =>
        this with
        {
            Initial = Initial.Copy(),
            Extended = Extended.Copy(),
            Hcc = Hcc with { }
        };
}
