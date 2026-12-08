#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Products;

namespace TenderTool.Infrastructure.Persistence;

public sealed record StateDocument
{
    public const int CurrentVersion = 1;

    public int SaveFormatVersion { get; init; } = CurrentVersion;
    public AppStateDocument Payload { get; init; } = new();

    public sealed record AppStateDocument
    {
        public int ActiveIndex { get; init; }
        public JsonObject Summary { get; init; } = [];
        public List<CategoryDocument> Categories { get; init; } = [];
        public List<QuoteDocument> Quotes { get; init; } = [];
    }

    public sealed record CategoryDocument
    {
        public int Id { get; init; }
        public string Name { get; init; } = string.Empty;
    }

    public sealed record QuoteDocument
    {
        public string Name { get; init; } = string.Empty;
        public SchemeDocument Scheme { get; init; } = new();
        public List<CategoryAssignmentDocument> Allocations { get; init; } = [];
        public List<CategoryAssignmentDocument> Locks { get; init; } = [];
        public Dictionary<string, string> SchemeCodes { get; init; } = [];
        public Dictionary<string, string?> PreferredVariants { get; init; } = [];
        public Dictionary<string, string?>? Selection { get; init; }
        public List<ProductCategoryDocument> ProductCategories { get; init; } = [];
        public PremiumRefundDocument PremiumRefund { get; init; } = new();
        public List<BenefitEntryDocument> Benefits { get; init; } = [];
        public MemberCensusDocument Members { get; init; } = new();
        public List<ClaimsHistoryDocument> ClaimsHistories { get; init; } = [];
    }

    public sealed record SchemeDocument
    {
        public SchemeDetailsDocument Details { get; init; } = new();
        public CommissionDocument Commission { get; init; } = new();
        public FeeDocument Fees { get; init; } = new();
        public RatingDocument Rating { get; init; } = new();
    }

    public sealed record SchemeDetailsDocument
    {
        public string QuoteType { get; init; } = "New Business";
        public string QuoteGroup { get; init; } = string.Empty;
        public int QuoteNumber { get; init; } = 1;
        public string Doer { get; init; } = string.Empty;
        public string Checker { get; init; } = string.Empty;
        public string SchemeName { get; init; } = string.Empty;
        public DateOnly? EffectiveDateOfData { get; init; }
        public DateOnly? CalculationDate { get; init; }
        public DateOnly? CommencementDate { get; init; }
        public string Intermediary { get; init; } = "Broker";
        public string Broker { get; init; } = string.Empty;
        public string ClientManager { get; init; } = string.Empty;
        public string Branch { get; init; } = string.Empty;
        public bool IsAlexanderForbesScheme { get; init; }
    }

    public sealed record CommissionDocument
    {
        public string ScaleCountry { get; init; } = "South Africa";
        public decimal? PercentageApplied { get; init; } = 1.0m;
        public bool InitialCommission { get; init; }
        public bool CollectionCommission { get; init; }
        public decimal? CollectionFeePercentageOfApi { get; init; }
        public bool IncludeVat { get; init; }
        public bool NamibianStampDuty { get; init; }
    }

    public sealed record FeeDocument
    {
        public string PremiumFrequency { get; init; } = "Monthly";
        public string Structure { get; init; } = "Standard";
        public decimal? GlaAnnualRandFee { get; init; }
        public decimal? GlaAdminFeePercentageOfApi { get; init; }
    }

    public sealed record RatingDocument
    {
        public string PrimaryIndustry { get; init; } = string.Empty;
        public string SecondaryIndustry { get; init; } = string.Empty;
        public string RatingRegion { get; init; } = string.Empty;
        public string SalaryDefinition { get; init; } = "Pensionable";
        public decimal? PearTgpPercentage { get; init; }
    }

    public sealed record CategoryAssignmentDocument
    {
        public string ProductCode { get; init; } = string.Empty;
        public List<int> CategoryIds { get; init; } = [];
    }

    public sealed record ProductCategoryDocument
    {
        public string ProductCode { get; init; } = string.Empty;
        public int CategoryId { get; init; }
        public string? Variant { get; init; }
        public List<ProductFieldValueDocument> Fields { get; init; } = [];
    }

    public sealed record ProductFieldValueDocument
    {
        public string Key { get; init; } = string.Empty;
        public ProductFieldValueKind? Kind { get; init; }
        public bool? BooleanValue { get; init; }
        public long? IntegerValue { get; init; }
        public decimal? NumberValue { get; init; }
        public string? TextValue { get; init; }
    }

    public sealed record PremiumRefundDocument
    {
        public bool Enabled { get; init; }
        public int? Period { get; init; } = 3;
        public string PremiumDefinition { get; init; } = "Gross Premium";
        public decimal? SharePct { get; init; } = 0.5m;
        public decimal? PctOfPremium { get; init; } = 0.85m;
        public string LossesCarriedForward { get; init; } = "Yes";
        public decimal? ProLoading { get; init; } = 0.03m;
        public Dictionary<string, bool> Applies { get; init; } = [];
    }

    public sealed record BenefitEntryDocument
    {
        public string ProductCode { get; init; } = string.Empty;
        public int CategoryId { get; init; }
        public BenefitValueDocument Value { get; init; } = new();
        public bool IsDetail { get; init; }
    }

    public enum BenefitKind
    {
        GipTip,
        ExtendedFamily,
        Orb
    }

    public sealed record BenefitValueDocument
    {
        public BenefitKind Kind { get; init; }
        public string CategoryName { get; init; } = string.Empty;
        public PeriodDocument Initial { get; init; } = new();
        public PeriodDocument Extended { get; init; } = new();
        public string WaiverPctSpecified { get; init; } = "N/A";
        public decimal? EmployerWaiver { get; init; }
        public decimal? EmployeeWaiver { get; init; }
        public HccDocument Hcc { get; init; } = new();
        public string ExtOtherFamSelected { get; init; } = "No";
        public string ExtParentsSelected { get; init; } = "Yes";
        public decimal? ProportionMales { get; init; }
        public decimal? AverageAnnualSalary { get; init; }
        public string ExtendedParentDistAvailable { get; init; } = "No";
        public string ExtendedFamilyDistAvailable { get; init; } = "No";
        public List<AgeBandDocument> ParentBands { get; init; } = [];
        public List<AgeBandDocument> FamilyBands { get; init; } = [];
        public string? BenefitStructure { get; init; }
        public string? RandOrMultiple { get; init; }
        public decimal? MaxTotalFlexCover { get; init; }
        public decimal? MaxOnJoining { get; init; }
        public decimal? MaxAtAnniversary { get; init; }
        public decimal? MaxLifeEvent { get; init; }
        public string? AgeDefinition { get; init; }
        public int? SpecifiedDateDay { get; init; }
        public string? SpecifiedDateMonth { get; init; }
        public decimal? IncrementsOffered { get; init; }
        public string? CoreCoverApplicable1 { get; init; }
        public string? SeparateCoreOrbCombination1 { get; init; }
        public List<OrbAgeBandDocument> OrbAgeBands { get; init; } = [];
        public string? FlexibleIncrementsAllowed { get; init; }
        public decimal? MaxLevelChange { get; init; }
        public string? TotalInsuredEohDisplayBasedOn { get; init; }
        public decimal? MaxVoluntaryFlex { get; init; }
        public string? CoreCoverApplicable2 { get; init; }
        public string? SeparateCoreOrbCombination2 { get; init; }
        public List<OrbFlexCategoryDocument> FlexCategories { get; init; } = [];
    }

    public sealed record PeriodDocument
    {
        public string DisabilityType { get; init; } = "Own Occ, Any Empl";
        public string InitialPeriod { get; init; } = "24 months";
        public string WaiverIncluded { get; init; } = "No";
        public List<BenefitLayerDocument> Layers { get; init; } = [];
        public decimal? PlusAdditionalPct { get; init; }
        public decimal? PlusAdditionalThreshold { get; init; }
        public decimal? OverallMaximum { get; init; }
    }

    public sealed record BenefitLayerDocument
    {
        public decimal? Pct { get; init; }
        public decimal? Threshold { get; init; }
    }

    public sealed record HccDocument
    {
        public string Include { get; init; } = "No";
        public int? PaymentPeriodMonths { get; init; } = 12;
        public string PaymentType { get; init; } = "Nominal Amount";
        public decimal? NominalAmount { get; init; }
        public string EscalationType { get; init; } = "Same as Core";
        public decimal? EscalationPct { get; init; }
    }

    public sealed record AgeBandDocument
    {
        public int? StartAge { get; init; }
        public int? EndAge { get; init; }
        public decimal? Cover { get; init; }
    }

    public sealed record OrbAgeBandDocument
    {
        public decimal? StartAge { get; init; }
    }

    public sealed record OrbFlexCategoryDocument
    {
        public string Label { get; init; } = string.Empty;
        public decimal? Multiple { get; init; }
    }

    public sealed record MemberCensusDocument
    {
        public List<MemberSheetDocument> Sheets { get; init; } = [];
        public QuoteLineageDocument? Lineage { get; init; }
    }

    public sealed record MemberSheetDocument
    {
        public string Name { get; init; } = string.Empty;
        public List<MemberRowDocument> Rows { get; init; } = [];
    }

    public sealed record MemberRowDocument
    {
        public string Name { get; init; } = string.Empty;
        public string MemberId { get; init; } = string.Empty;
        public string Gender { get; init; } = string.Empty;
        public string Dob { get; init; } = string.Empty;
        public double? Salary { get; init; }
        public string Status { get; init; } = string.Empty;
        public string DateOfDisability { get; init; } = string.Empty;
        public int? GlaCat { get; init; }
        public int? FcCat { get; init; }
        public int? GipCat { get; init; }
        public int? TipCat { get; init; }
        public string MaritalStatus { get; init; } = string.Empty;
        public string DobFlag { get; init; } = string.Empty;
        public string SalFlag { get; init; } = string.Empty;
        public string MasterFlag { get; init; } = string.Empty;
        public string Comment { get; init; } = string.Empty;
        public string MemberRowId { get; init; } = string.Empty;
        public int? SourceRowNumber { get; init; }
        public string RowOrigin { get; init; } = string.Empty;
        public string ParentMemberRowId { get; init; } = string.Empty;
        public int? CategoryFlag { get; init; }
        public decimal? Nra { get; init; }
        public string HccWaiver { get; init; } = string.Empty;
        public double? WaiverPct { get; init; }
    }

    public sealed record QuoteLineageDocument
    {
        public int SchemaVersion { get; init; }
        public required string SourceDatasetId { get; init; }
        public required string QuoteDatasetId { get; init; }
        public string? DerivedFromDatasetId { get; init; }
        public string? LineageStatus { get; init; }
        public required string CreatedAt { get; init; }
        public JsonNode? InitialSnapshot { get; init; }
        public List<JsonObject> Changes { get; init; } = [];
        public JsonNode? FinalSnapshot { get; init; }
    }
}
