#nullable enable

using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Products;

public sealed class FcCategory : IProductRuleCategory
{
    private string _familyUnit = "";
    private decimal? _insuredSpouse;
    private decimal? _child14Plus;
    private decimal? _child6To13;
    private decimal? _child2To5;
    private decimal? _childUnder2;
    private decimal? _childStillborn;

    public string CategoryName { get; set; } = "";
    public bool PensionerCategory { get; set; }
    public bool DeferredRetirals { get; set; }
    public int? DeferredRetirementAge { get; set; }
    public decimal? Nra { get; set; }
    public string? NraText { get; set; }
    public int? MaximumNoOfSpouses { get; set; }
    public bool IncludeCoverToContinue { get; set; }
    public bool PaidUpBenefits { get; set; }
    public bool DeathPaidUpBenefits { get; set; }
    public bool LsdbPaidUpBenefits { get; set; }
    public bool DeathAndLsdbPaidUpBenefits { get; set; }
    public string FamilyUnit
    {
        get => _familyUnit;
        set
        {
            _familyUnit = value;
            if (IsMemberOnly)
            {
                ClearFamilyDependents();
            }
        }
    }

    public decimal? PrimaryInsuredPerson { get; set; }
    public decimal? InsuredSpouse
    {
        get => _insuredSpouse;
        set => _insuredSpouse = IsMemberOnly ? null : value;
    }
    public decimal? Child14Plus
    {
        get => _child14Plus;
        set => _child14Plus = IsMemberOnly ? null : value;
    }
    public decimal? Child6To13
    {
        get => _child6To13;
        set => _child6To13 = IsMemberOnly ? null : value;
    }
    public decimal? Child2To5
    {
        get => _child2To5;
        set => _child2To5 = IsMemberOnly ? null : value;
    }
    public decimal? ChildUnder2
    {
        get => _childUnder2;
        set => _childUnder2 = IsMemberOnly ? null : value;
    }
    public decimal? ChildStillborn
    {
        get => _childStillborn;
        set => _childStillborn = IsMemberOnly ? null : value;
    }
    public decimal? ParentsCover { get; set; }

    public bool HasVariantField => false;

    public string? Variant
    {
        get => null;
        set { }
    }

    public bool HasField(string key) =>
        key is "category_name"
            or "pensioner_category"
            or "deferred_retirals"
            or "deferred_retirement_age"
            or "nra"
            or "maximum_no_of_spouses"
            or "include_cover_to_continue"
            or "paid_up_benefits"
            or "death_paid_up_benefits"
            or "lsdb_paid_up_benefits"
            or "death_and_lsdb_paid_up_benefits"
            or "family_unit"
            or "primary_insured_person"
            or "insured_spouse"
            or "child_14_plus"
            or "child_6_13"
            or "child_2_5"
            or "child_under_2"
            or "child_stillborn"
            or "parents_cover";

    public void SetFieldValue(string key, ProductFieldValue? value)
    {
        switch (key)
        {
            case "category_name":
                CategoryName = value is null
                    ? ""
                    : AccidentalDeathCategory.PythonString(value);
                break;
            case "pensioner_category":
                PensionerCategory = EducationCategory.ToBoolean(value);
                break;
            case "deferred_retirals":
                DeferredRetirals = EducationCategory.ToBoolean(value);
                break;
            case "deferred_retirement_age":
                DeferredRetirementAge = EducationCategory.ToInteger(value);
                break;
            case "nra":
                if (value?.Kind == ProductFieldValueKind.Text)
                {
                    Nra = null;
                    NraText = value.Value.TextValue;
                }
                else
                {
                    Nra = EducationCategory.ToDecimal(value);
                    NraText = null;
                }
                break;
            case "maximum_no_of_spouses":
                MaximumNoOfSpouses = EducationCategory.ToInteger(value);
                break;
            case "include_cover_to_continue":
                IncludeCoverToContinue = EducationCategory.ToBoolean(value);
                break;
            case "paid_up_benefits":
                PaidUpBenefits = EducationCategory.ToBoolean(value);
                break;
            case "death_paid_up_benefits":
                DeathPaidUpBenefits = EducationCategory.ToBoolean(value);
                break;
            case "lsdb_paid_up_benefits":
                LsdbPaidUpBenefits = EducationCategory.ToBoolean(value);
                break;
            case "death_and_lsdb_paid_up_benefits":
                DeathAndLsdbPaidUpBenefits = EducationCategory.ToBoolean(value);
                break;
            case "family_unit":
                FamilyUnit = AccidentalDeathCategory.IsTruthy(value)
                    ? AccidentalDeathCategory.PythonString(value)
                    : "";
                break;
            case "primary_insured_person":
                PrimaryInsuredPerson = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "insured_spouse":
                InsuredSpouse = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "child_14_plus":
                Child14Plus = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "child_6_13":
                Child6To13 = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "child_2_5":
                Child2To5 = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "child_under_2":
                ChildUnder2 = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "child_stillborn":
                ChildStillborn = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "parents_cover":
                ParentsCover = AccidentalDeathCategory.ToDecimal(value);
                break;
        }
    }

    public bool TryGetFieldValue(string key, out ProductFieldValue? value)
    {
        switch (key)
        {
            case "category_name":
                value = ProductFieldValue.FromText(CategoryName);
                return true;
            case "pensioner_category":
                value = ProductFieldValue.FromBoolean(PensionerCategory);
                return true;
            case "deferred_retirals":
                value = ProductFieldValue.FromBoolean(DeferredRetirals);
                return true;
            case "deferred_retirement_age":
                value = DeferredRetirementAge is { } age
                    ? ProductFieldValue.FromInteger(age)
                    : null;
                return true;
            case "nra":
                value = NraText is not null
                    ? ProductFieldValue.FromText(NraText)
                    : Nra is { } nra ? ProductFieldValue.FromNumber(nra) : null;
                return true;
            case "maximum_no_of_spouses":
                value = MaximumNoOfSpouses is { } spouses
                    ? ProductFieldValue.FromInteger(spouses)
                    : null;
                return true;
            case "include_cover_to_continue":
                value = ProductFieldValue.FromBoolean(IncludeCoverToContinue);
                return true;
            case "paid_up_benefits":
                value = ProductFieldValue.FromBoolean(PaidUpBenefits);
                return true;
            case "death_paid_up_benefits":
                value = ProductFieldValue.FromBoolean(DeathPaidUpBenefits);
                return true;
            case "lsdb_paid_up_benefits":
                value = ProductFieldValue.FromBoolean(LsdbPaidUpBenefits);
                return true;
            case "death_and_lsdb_paid_up_benefits":
                value = ProductFieldValue.FromBoolean(DeathAndLsdbPaidUpBenefits);
                return true;
            case "family_unit":
                value = ProductFieldValue.FromText(FamilyUnit);
                return true;
            case "primary_insured_person":
                value = ToNumber(PrimaryInsuredPerson);
                return true;
            case "insured_spouse":
                value = ToNumber(InsuredSpouse);
                return true;
            case "child_14_plus":
                value = ToNumber(Child14Plus);
                return true;
            case "child_6_13":
                value = ToNumber(Child6To13);
                return true;
            case "child_2_5":
                value = ToNumber(Child2To5);
                return true;
            case "child_under_2":
                value = ToNumber(ChildUnder2);
                return true;
            case "child_stillborn":
                value = ToNumber(ChildStillborn);
                return true;
            case "parents_cover":
                value = ToNumber(ParentsCover);
                return true;
            default:
                value = null;
                return false;
        }
    }

    private static ProductFieldValue? ToNumber(decimal? value) =>
        value is { } number ? ProductFieldValue.FromNumber(number) : null;

    private bool IsMemberOnly =>
        string.Equals(FamilyUnit.Trim(), "Member", StringComparison.OrdinalIgnoreCase);

    private void ClearFamilyDependents()
    {
        _insuredSpouse = null;
        _child14Plus = null;
        _child6To13 = null;
        _child2To5 = null;
        _childUnder2 = null;
        _childStillborn = null;
    }
}
