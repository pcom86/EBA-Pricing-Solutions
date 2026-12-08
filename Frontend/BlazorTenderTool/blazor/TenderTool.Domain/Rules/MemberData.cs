#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Rules;

public static class MemberData
{
    public const int AgeMin = 15;
    public const int AgeMax = 75;
    public const int CategoryMin = 1000;
    public const int CategoryMax = 1019;
    public const string RuleGenderCase = "Gender: upper-case / trim spaces";
    public const string RuleGenderWord = "Gender: 'Male' / 'Female' → M / F";
    public const string RuleStatusCase = "Status: upper-case / trim spaces";
    public const string RuleStatusWord = "Status: words (Active, Pensioner, Disabled, Ill Health) → code";
    public const string MasterSheet = "Member Data";

    private const string GlaSheet = "Member Data - GLA";
    private const string FcSheet = "Member Data - FC";
    private const string GipSheet = "Member Data - GIP";
    private const string TipSheet = "Member Data - TIP";
    private const string SpSheet = "Member Data - SP";

    public static IReadOnlyList<string> FamilyCodes { get; } =
        Array.AsReadOnly(["GLA", "FC", "GIP", "TIP", "SP"]);
    public static IReadOnlyList<string> AllSheets { get; } =
        Array.AsReadOnly([MasterSheet, GlaSheet, FcSheet, GipSheet, TipSheet, SpSheet]);

    private static readonly (string Field, string Label)[] CategoryFields =
    [
        ("GlaCat", "GLA"),
        ("FcCat", "FC"),
        ("GipCat", "GIP"),
        ("TipCat", "TIP")
    ];
    private static readonly bool EnableSaIdChecks = true;
    private static readonly IReadOnlyList<MemberSheetColumn> MasterColumns = Array.AsReadOnly(
    [
        Column("name", "Member Name", MemberSheetColumnKind.Text),
        Column("member_id", "ID number", MemberSheetColumnKind.Text),
        Column("gender", "Gender", MemberSheetColumnKind.Text),
        Column("dob", "Date of Birth", MemberSheetColumnKind.Date),
        Column("salary", "Annual salary", MemberSheetColumnKind.Number),
        Column("status", "Status", MemberSheetColumnKind.Text),
        Column("date_of_disability", "Date of Disability", MemberSheetColumnKind.Date),
        Column("gla_cat", "GLA Category", MemberSheetColumnKind.Integer),
        Column("fc_cat", "FC Category", MemberSheetColumnKind.Integer),
        Column("gip_cat", "GIP Category", MemberSheetColumnKind.Integer),
        Column("tip_cat", "TIP Category", MemberSheetColumnKind.Integer),
        Column("marital_status", "Marital Status", MemberSheetColumnKind.Text),
        Column("dob_flag", "DOB Flag", MemberSheetColumnKind.Flag),
        Column("sal_flag", "Salary Flag", MemberSheetColumnKind.Flag),
        Column("master_flag", "Flag", MemberSheetColumnKind.ReadOnly),
        Column("comment", "Comment", MemberSheetColumnKind.ReadOnly)
    ]);
    private static readonly IReadOnlyList<MemberSheetColumn> GlaColumns = Array.AsReadOnly(
    [
        Column("name", "Member Name", MemberSheetColumnKind.Text),
        Column("member_id", "ID number", MemberSheetColumnKind.Text),
        Column("gender", "Gender", MemberSheetColumnKind.Text),
        Column("dob", "Date of Birth", MemberSheetColumnKind.Date),
        Column("salary", "Annual salary", MemberSheetColumnKind.Number),
        Column("category_flag", "Category Flag", MemberSheetColumnKind.Integer),
        Column("status", "Status", MemberSheetColumnKind.Text),
        Column("date_of_disability", "Date of Disability", MemberSheetColumnKind.Date),
        Column(null, "GLA", MemberSheetColumnKind.Calculated),
        Column(null, "LSDB", MemberSheetColumnKind.Calculated),
        Column(null, "CI", MemberSheetColumnKind.Calculated),
        Column(null, "Spouse's Life Cover", MemberSheetColumnKind.Calculated),
        Column(null, "Spouse's DB", MemberSheetColumnKind.Calculated),
        Column(null, "Dismemberment", MemberSheetColumnKind.Calculated),
        Column(null, "Accident Death", MemberSheetColumnKind.Calculated),
        Column(null, "Accident DB", MemberSheetColumnKind.Calculated),
        Column(null, "Terminal Illness", MemberSheetColumnKind.Calculated),
        Column(null, "Non Reduced", MemberSheetColumnKind.Calculated),
        Column(null, "Reduced", MemberSheetColumnKind.Calculated),
        Column(null, "Spouse's & Children's Or Educ Guardian", MemberSheetColumnKind.Calculated),
        Column("nra", "NRA", MemberSheetColumnKind.Number),
        Column("dob_flag", "DOB Flag", MemberSheetColumnKind.Flag),
        Column("sal_flag", "Salary Flag", MemberSheetColumnKind.Flag),
        Column("master_flag", "Flag", MemberSheetColumnKind.ReadOnly),
        Column("comment", "Comment", MemberSheetColumnKind.ReadOnly)
    ]);
    private static readonly IReadOnlyList<MemberSheetColumn> FcColumns = Array.AsReadOnly(
    [
        Column("name", "Member Name", MemberSheetColumnKind.Text),
        Column("member_id", "ID number", MemberSheetColumnKind.Text),
        Column("gender", "Gender", MemberSheetColumnKind.Text),
        Column("dob", "Date of Birth", MemberSheetColumnKind.Date),
        Column("salary", "Annual salary", MemberSheetColumnKind.Number),
        Column("category_flag", "Category Flag", MemberSheetColumnKind.Integer),
        Column("status", "Status", MemberSheetColumnKind.Text),
        Column("date_of_disability", "Date of Disability", MemberSheetColumnKind.Date),
        Column("nra", "NRA", MemberSheetColumnKind.Number),
        Column("dob_flag", "DOB Flag", MemberSheetColumnKind.Flag),
        Column("sal_flag", "Salary Flag", MemberSheetColumnKind.Flag),
        Column("master_flag", "Flag", MemberSheetColumnKind.ReadOnly),
        Column("comment", "Comment", MemberSheetColumnKind.ReadOnly)
    ]);
    private static readonly IReadOnlyList<MemberSheetColumn> GipColumns = Array.AsReadOnly(
    [
        Column("name", "Member Name", MemberSheetColumnKind.Text),
        Column("member_id", "ID number", MemberSheetColumnKind.Text),
        Column("gender", "Gender", MemberSheetColumnKind.Text),
        Column("dob", "Date of Birth", MemberSheetColumnKind.Date),
        Column("salary", "Annual salary", MemberSheetColumnKind.Number),
        Column("hcc_waiver", "HCC Waiver", MemberSheetColumnKind.Text),
        Column("category_flag", "Category Flag", MemberSheetColumnKind.Integer),
        Column("nra", "NRA", MemberSheetColumnKind.Number),
        Column("waiver_pct", "Waiver %", MemberSheetColumnKind.Number),
        Column("dob_flag", "DOB Flag", MemberSheetColumnKind.Flag),
        Column("sal_flag", "Salary Flag", MemberSheetColumnKind.Flag),
        Column("master_flag", "Flag", MemberSheetColumnKind.ReadOnly),
        Column("comment", "Comment", MemberSheetColumnKind.ReadOnly)
    ]);
    private static readonly IReadOnlyList<MemberSheetColumn> SpColumns = Array.AsReadOnly(
    [
        Column("name", "Member Name", MemberSheetColumnKind.Text),
        Column("member_id", "ID number", MemberSheetColumnKind.Text),
        Column("gender", "Gender", MemberSheetColumnKind.Text),
        Column("dob", "Date of Birth", MemberSheetColumnKind.Date),
        Column("salary", "Annual salary", MemberSheetColumnKind.Number),
        Column("category_flag", "Category Flag", MemberSheetColumnKind.Integer),
        Column("status", "Status", MemberSheetColumnKind.Text),
        Column("date_of_disability", "Date of Disability", MemberSheetColumnKind.Date),
        Column(null, "Spouse's Life Cover", MemberSheetColumnKind.Calculated),
        Column(null, "Spouse's DB", MemberSheetColumnKind.Calculated),
        Column("dob_flag", "DOB Flag", MemberSheetColumnKind.Flag),
        Column("sal_flag", "Salary Flag", MemberSheetColumnKind.Flag),
        Column("master_flag", "Flag", MemberSheetColumnKind.ReadOnly),
        Column("comment", "Comment", MemberSheetColumnKind.ReadOnly)
    ]);
    private static readonly (string Family, string ProductCode)[] NraMemberFamilies =
    [
        ("GLA", "GLA"),
        ("FC", "FC"),
        ("GIP", "GIP"),
        ("TIP", "TIP")
    ];

    private static MemberSheetColumn Column(
        string? field,
        string header,
        MemberSheetColumnKind kind) =>
        new(field, header, kind);

    private static string ProductSheet(string family) =>
        family switch
        {
            "GLA" => GlaSheet,
            "FC" => FcSheet,
            "GIP" => GipSheet,
            "TIP" => TipSheet,
            "SP" => SpSheet,
            _ => throw new ArgumentOutOfRangeException(nameof(family))
        };

    private static CategoryId? FindCategory(CategorySet categories, int categoryCode)
    {
        var categoryId = FindCategoryId(categoryCode);
        return categoryId is CategoryId id && categories.Get(id) is not null
            ? id
            : null;
    }

    private static CategoryId? FindCategoryId(int categoryCode)
    {
        return categoryCode is >= CategoryId.FirstCode
            and < CategoryId.FirstCode + CategoryId.MaximumCount
                ? new CategoryId(categoryCode)
                : null;
    }

    public static int AgeOn(DateOnly asOf, DateOnly dob)
    {
        var age = asOf.Year - dob.Year;
        if ((dob.Month, dob.Day).CompareTo((asOf.Month, asOf.Day)) > 0)
        {
            age--;
        }

        return age;
    }

    public static bool IsValidCategory(object? value)
    {
        if (Coerce.AsNum(value, asInt: false) is not double number)
        {
            return false;
        }

        return double.IsFinite(number)
            && Math.Truncate(number) == number
            && number >= CategoryMin
            && number <= CategoryMax;
    }

    public static bool IsLuhnValid(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var digits = value.EnumerateRunes().ToArray();
        var total = 0;
        for (var index = 0; index < digits.Length; index++)
        {
            var digit = digits[digits.Length - 1 - index].Value - '0';
            if (index % 2 == 1)
            {
                digit *= 2;
                if (digit > 9)
                {
                    digit -= 9;
                }
            }

            total += digit;
        }

        return total % 10 == 0;
    }

    public static IReadOnlyList<MemberSheetColumn> ColumnsFor(string? sheet) =>
        sheet switch
        {
            GlaSheet => GlaColumns,
            FcSheet => FcColumns,
            GipSheet => GipColumns,
            TipSheet => GipColumns,
            SpSheet => SpColumns,
            _ => MasterColumns
        };

    public static MemberCensus NewMemberBook()
    {
        var book = new MemberCensus();
        foreach (var sheet in AllSheets)
        {
            book.SetSheetRows(sheet, []);
        }

        return book;
    }

    public static bool IsDb(MemberRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return MemberText.PythonUpper(MemberText.PythonStrip(row.Status)) == "DB"
            || MemberText.PythonStrip(row.DateOfDisability).Length > 0;
    }

    public static bool IsMarried(MemberRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var status = MemberText.PythonUpper(MemberText.PythonStrip(row.MaritalStatus));
        return status is "MARRD" or "CUS MD" or "MARRIED" or "M" or "YES" or "Y" or "1" or "TRUE"
            or "MARITAL STATUS = MARRIED";
    }

    public static int? FamilyCategory(MemberRow row, string family)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(family);
        return family switch
        {
            "FC" => row.FcCat,
            "GIP" => row.GipCat,
            "TIP" => row.TipCat,
            _ => row.GlaCat
        };
    }

    public static IReadOnlyList<MemberRow> DeriveMembers(IEnumerable<MemberRow> rows, string family)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(family);
        var derived = new List<MemberRow>();
        foreach (var row in rows)
        {
            if (row.IsBlank())
            {
                continue;
            }

            if (family == "SP")
            {
                if (!IsMarried(row) || IsDb(row))
                {
                    continue;
                }
            }
            else if (IsDb(row))
            {
                continue;
            }

            derived.Add(row);
        }

        return derived;
    }

    public static IReadOnlyList<string> CopyMasterToSheets(
        MemberCensus book,
        IEnumerable<string>? families = null)
    {
        ArgumentNullException.ThrowIfNull(book);
        var selectedFamilies = families is null
            ? new HashSet<string>(FamilyCodes, StringComparer.Ordinal)
            : new HashSet<string>(families, StringComparer.Ordinal);
        var chosen = FamilyCodes.Where(selectedFamilies.Contains).ToArray();
        var masterRows = book.GetSheetRows(MasterSheet);
        foreach (var family in chosen)
        {
            var copies = new List<MemberRow>();
            foreach (var row in DeriveMembers(masterRows, family))
            {
                if (MemberText.IsBlank(row.MemberRowId))
                {
                    row.MemberRowId = MemberLineage.NewMemberRowId();
                }

                if (MemberText.IsBlank(row.RowOrigin))
                {
                    row.RowOrigin = MemberLineage.RowOriginLegacyBaseline;
                }

                var copy = CopyMemberRow(row);
                copy.ParentMemberRowId = row.MemberRowId;
                copy.RowOrigin = MemberLineage.RowOriginMasterDerived;
                copy.CategoryFlag = FamilyCategory(row, family);
                copies.Add(copy);
            }

            book.SetSheetRows(ProductSheet(family), copies);
        }

        return chosen;
    }

    public static IReadOnlyList<ValidationIssue> ValidateCustomNra(
        Quote quote,
        CategorySet categories)
    {
        ArgumentNullException.ThrowIfNull(quote);
        ArgumentNullException.ThrowIfNull(categories);
        var issues = new List<ValidationIssue>();
        foreach (var (family, productCode) in NraMemberFamilies)
        {
            var rows = quote.Members.GetSheetRows(ProductSheet(family));
            for (var index = 0; index < rows.Count; index++)
            {
                var row = rows[index];
                if (row.IsBlank() || row.CategoryFlag is not int categoryCode)
                {
                    continue;
                }

                var categoryId = FindCategory(categories, categoryCode);
                if (categoryId is not CategoryId id
                    || !quote.IsAllocated(productCode, id)
                    || quote.Benefit(productCode, id) is not IProductRuleCategory benefit
                    || !benefit.TryGetFieldValue("nra", out var nra)
                    || nra is not { Kind: ProductFieldValueKind.Text, TextValue: { } text }
                    || !MemberNraSetting.FromText(text).IsCustom
                    || row.Nra.HasValue)
                {
                    continue;
                }

                issues.Add(new ValidationIssue(
                    "members",
                    "nra",
                    index,
                    $"{family} category {categoryCode} has Custom NRA selected - "
                    + "this member's own NRA is required."));
            }
        }

        return issues;
    }

    public static (double? ProportionMales, double? AverageAnnualSalary) FcCoveredPopulationStats(Quote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var calcDate = quote.Scheme.Details.CalculationDate;
        if (calcDate is null)
        {
            return (null, null);
        }

        var maleCount = 0;
        var totalCount = 0;
        var salarySum = 0d;
        foreach (var row in quote.Members.GetSheetRows(FcSheet))
        {
            if (!TryFcPopulationContribution(quote, row, calcDate.Value, out var isMale, out var salary))
            {
                continue;
            }

            totalCount++;
            if (isMale)
            {
                maleCount++;
            }
            salarySum += salary;
        }

        return totalCount == 0
            ? (null, null)
            : ((double)maleCount / totalCount, salarySum / totalCount);
    }

    private static bool TryFcPopulationContribution(
        Quote quote, MemberRow row, DateOnly calcDate, out bool isMale, out double salary)
    {
        isMale = false;
        salary = 0;
        if (row.IsBlank() || row.FcCat is not int categoryCode
            || FindCategoryId(categoryCode) is not CategoryId id
            || !quote.IsAllocated("FC", id)
            || quote.Benefit("FC", id) is not FcCategory benefit)
        {
            return false;
        }

        var categoryNra = benefit.NraText is { } text
            ? MemberNraSetting.FromText(text)
            : benefit.Nra is { } number ? MemberNraSetting.FromNumber(number) : null;
        decimal nra;
        if (categoryNra is null) return false;
        if (categoryNra.IsCustom)
        {
            if (row.Nra is not decimal memberNra) return false;
            nra = memberNra;
        }
        else if (!categoryNra.TryGetNumber(out nra)) return false;

        var status = MemberText.PythonUpper(MemberText.PythonStrip(row.Status));
        var ceasingAge = benefit.DeferredRetirals && status != "DB"
            ? benefit.DeferredRetirementAge ?? nra
            : nra;
        var dob = Coerce.ParseDate(row.Dob);
        if (dob is null || AgeOn(calcDate, dob.Value) > ceasingAge) return false;
        isMale = MemberText.PythonUpper(MemberText.PythonStrip(row.Gender)) == "M";
        salary = row.Salary ?? 0;
        return true;
    }

    internal static MemberRow CopyMemberRow(MemberRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new MemberRow
        {
            Name = row.Name,
            MemberId = row.MemberId,
            Gender = row.Gender,
            Dob = row.Dob,
            Salary = row.Salary,
            Status = row.Status,
            DateOfDisability = row.DateOfDisability,
            GlaCat = row.GlaCat,
            FcCat = row.FcCat,
            GipCat = row.GipCat,
            TipCat = row.TipCat,
            MaritalStatus = row.MaritalStatus,
            DobFlag = row.DobFlag,
            SalFlag = row.SalFlag,
            MasterFlag = row.MasterFlag,
            Comment = row.Comment,
            MemberRowId = row.MemberRowId,
            SourceRowNumber = row.SourceRowNumber,
            RowOrigin = row.RowOrigin,
            ParentMemberRowId = row.ParentMemberRowId,
            CategoryFlag = row.CategoryFlag,
            Nra = row.Nra,
            HccWaiver = row.HccWaiver,
            WaiverPct = row.WaiverPct,
            Computed = row.Computed.DeepClone().AsObject()
        };
    }

    public static IdDerivation? DeriveFromId(string? rawId, DateOnly? calcDate)
    {
        var memberId = MemberText.PythonStrip(rawId);
        var zeroRestored = false;
        if (memberId.Length == 12 && IsAsciiDigits(memberId))
        {
            memberId = "0" + memberId;
            zeroRestored = true;
        }

        if (memberId.Length != 13 || !IsAsciiDigits(memberId))
        {
            return null;
        }

        var month = (memberId[2] - '0') * 10 + memberId[3] - '0';
        var day = (memberId[4] - '0') * 10 + memberId[5] - '0';
        if (month is < 1 or > 12 || day is < 1 or > 31 || !IsLuhnValid(memberId))
        {
            return null;
        }

        var gender = memberId[6] < '5' ? "F" : "M";
        var year = (memberId[0] - '0') * 10 + memberId[1] - '0';
        var asOf = calcDate ?? DateOnly.FromDateTime(DateTime.Today);
        var candidates = new List<DateOnly>(capacity: 2);
        foreach (var century in new[] { 1900, 2000 })
        {
            DateOnly candidate;
            try
            {
                candidate = new DateOnly(century + year, month, day);
            }
            catch (ArgumentOutOfRangeException)
            {
                continue;
            }

            var age = AgeOn(asOf, candidate);
            if (age >= AgeMin && age <= AgeMax)
            {
                candidates.Add(candidate);
            }
        }

        return candidates.Count == 1
            ? new IdDerivation(memberId, zeroRestored, gender, candidates[0], DobAmbiguous: false)
            : new IdDerivation(memberId, zeroRestored, gender, Dob: null, DobAmbiguous: true);
    }

    public static string StatusKey(string? raw)
    {
        var normalized = MemberText.PythonUpper(
            (raw ?? string.Empty)
                .Replace("-", " ", StringComparison.Ordinal)
                .Replace("_", " ", StringComparison.Ordinal));
        return string.Join(
            " ",
            MemberText.PythonSplit(normalized));
    }

    public static IReadOnlyDictionary<MemberSuggestionKey, MemberSuggestion> SuggestNormalisations(
        IReadOnlyList<MemberRow> rows,
        CategoryMasterData masterData)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var choices = new MemberChoiceOptions(masterData);
        var suggestions = new Dictionary<MemberSuggestionKey, MemberSuggestion>();
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (row.IsBlank())
            {
                continue;
            }

            MemberNormalisation.AddSuggestions(suggestions, row, index, choices);
        }

        return suggestions;
    }

    public static IReadOnlyDictionary<MemberSuggestionKey, MemberSuggestion> SuggestFixes(
        IReadOnlyList<MemberRow> rows,
        DateOnly? calcDate,
        CategoryMasterData masterData)
    {
        var suggestions = new Dictionary<MemberSuggestionKey, MemberSuggestion>();
        foreach (var pair in SuggestNormalisations(rows, masterData))
        {
            suggestions.Add(pair.Key, pair.Value);
        }

        foreach (var pair in SuggestIdFixes(rows, calcDate))
        {
            suggestions[pair.Key] = pair.Value;
        }

        return suggestions;
    }

    public static IReadOnlyDictionary<MemberSuggestionKey, MemberSuggestion> SuggestIdFixes(
        IReadOnlyList<MemberRow> rows,
        DateOnly? calcDate)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var suggestions = new Dictionary<MemberSuggestionKey, MemberSuggestion>();
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (row.IsBlank())
            {
                continue;
            }

            var derivation = DeriveFromId(row.MemberId, calcDate);
            if (derivation is null)
            {
                continue;
            }

            var provenance = "Derived from ID number"
                + (derivation.ZeroRestored ? " (leading 0 restored)" : string.Empty)
                + ", checksum verified";
            var currentGender = MemberText.PythonUpper(MemberText.PythonStrip(row.Gender));
            if (currentGender is not ("M" or "F") || currentGender != derivation.Gender)
            {
                suggestions[new MemberSuggestionKey(index, "gender")] = new MemberSuggestion(
                    "gender",
                    row.Gender ?? string.Empty,
                    derivation.Gender,
                    provenance);
            }

            if (derivation.Dob is DateOnly derivedDob)
            {
                var currentDob = Coerce.ParseDate(row.Dob);
                if (currentDob is null || currentDob.Value != derivedDob)
                {
                    suggestions[new MemberSuggestionKey(index, "dob")] = new MemberSuggestion(
                        "dob",
                        row.Dob ?? string.Empty,
                        derivedDob.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                        provenance);
                }
            }
        }

        return suggestions;
    }

    public static IReadOnlyList<DuplicateGroup> FindDuplicateGroups(IEnumerable<MemberRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var rowList = rows.ToArray();
        var idGroups = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var fingerprintGroups = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var hasMemberId = new bool[rowList.Length];
        for (var index = 0; index < rowList.Length; index++)
        {
            var row = rowList[index];
            if (!row.IsBlank())
            {
                var memberId = MemberText.PythonStrip(row.MemberId);
                hasMemberId[index] = memberId.Length > 0;
                if (memberId.Length > 0)
                {
                    AddIndex(idGroups, memberId, index);
                }

                var gender = MemberText.PythonUpper(MemberText.PythonStrip(row.Gender));
                var dob = Coerce.ParseDate(row.Dob);
                if (!MemberText.IsBlank(row.Name)
                    && (gender is "M" or "F")
                    && dob is not null
                    && row.Salary is double salary)
                {
                    var fingerprint = $"{MemberText.PythonUpper(MemberText.PythonStrip(row.Name))}|{gender}|"
                        + $"{dob.Value.DayNumber + 1}|{PythonFloatText(salary)}";
                    AddIndex(fingerprintGroups, fingerprint, index);
                }
            }
        }

        var groups = new List<DuplicateGroup>();
        var exactDuplicateRows = new HashSet<int>();
        foreach (var pair in idGroups)
        {
            if (pair.Value.Count > 1)
            {
                groups.Add(new DuplicateGroup("DUPLICATE", pair.Value.ToArray()));
                exactDuplicateRows.UnionWith(pair.Value);
            }
        }

        foreach (var pair in fingerprintGroups)
        {
            if (pair.Value.Count < 2
                || pair.Value.Any(exactDuplicateRows.Contains)
                || !pair.Value.Any(rowIndex => !hasMemberId[rowIndex]))
            {
                continue;
            }

            groups.Add(new DuplicateGroup("POSSIBLE", pair.Value.ToArray()));
        }

        return groups;
    }

    public static IReadOnlyList<ValidationIssue> ValidateCensus(
        IReadOnlyList<MemberRow> rows,
        DateOnly? calcDate,
        CategoryMasterData masterData,
        IEnumerable<int>? validCodes = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var choices = new MemberChoiceOptions(masterData);
        var date = calcDate ?? DateOnly.FromDateTime(DateTime.Today);
        var validSet = validCodes is null ? null : new HashSet<int>(validCodes);
        var issues = new List<ValidationIssue>();
        var identity = new CensusIdentity();

        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            ResetRowFlags(row);
            if (row.IsBlank())
            {
                continue;
            }

            var check = new RowCheck(
                index,
                row,
                date,
                validSet,
                issues,
                MemberText.PythonUpper(MemberText.PythonStrip(row.Gender)),
                MemberText.PythonUpper(MemberText.PythonStrip(row.Status)));
            RuleGender(check, choices);
            RuleDob(check);
            RuleSalary(check);
            RuleStatus(check, choices);
            RuleDisability(check);
            RuleCategories(check);
            RuleSaId(check);
            identity.Record(check);
            row.Comment = string.Join(" | ", check.Parts);
        }

        ApplyMasterFlags(rows, identity, issues);
        return issues;
    }

    private static void ResetRowFlags(MemberRow row)
    {
        row.DobFlag = string.Equals(
            MemberText.PythonUpper(MemberText.PythonStrip(row.DobFlag)),
            "ALLOW",
            StringComparison.Ordinal)
            ? row.DobFlag
            : string.Empty;
        row.SalFlag = string.Equals(
            MemberText.PythonUpper(MemberText.PythonStrip(row.SalFlag)),
            "ALLOW",
            StringComparison.Ordinal)
            ? row.SalFlag
            : string.Empty;
        row.MasterFlag = string.Empty;
        row.Comment = string.Empty;
    }

    private static void ApplyJudgement(RowCheck check, string flagField, string field, string reason)
    {
        if (reason.Length == 0)
        {
            SetJudgementFlag(check.Row, flagField, string.Empty);
            return;
        }

        var allowed = string.Equals(
            MemberText.PythonUpper(MemberText.PythonStrip(GetJudgementFlag(check.Row, flagField))),
            "ALLOW",
            StringComparison.Ordinal);
        SetJudgementFlag(check.Row, flagField, allowed ? "Allow" : "Investigate");
        check.Report(
            field,
            (allowed ? "[Allowed] " : string.Empty) + reason,
            reason,
            allowed ? ValidationSeverity.Warning : ValidationSeverity.Error,
            investigate: !allowed);
    }

    private static string GetJudgementFlag(MemberRow row, string flagField)
    {
        return flagField switch
        {
            "dob_flag" => row.DobFlag ?? string.Empty,
            "sal_flag" => row.SalFlag ?? string.Empty,
            _ => throw new ArgumentOutOfRangeException(nameof(flagField))
        };
    }

    private static void SetJudgementFlag(MemberRow row, string flagField, string value)
    {
        switch (flagField)
        {
            case "dob_flag":
                row.DobFlag = value;
                break;
            case "sal_flag":
                row.SalFlag = value;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(flagField));
        }
    }

    private static string DobReason(DateOnly? dob, DateOnly calcDate)
    {
        if (dob is null)
        {
            return "DOB invalid or missing";
        }

        if (dob.Value >= calcDate)
        {
            return "DOB is today or in the future";
        }

        var age = AgeOn(calcDate, dob.Value);
        if (age < AgeMin)
        {
            return $"Age below minimum ({age} < {AgeMin})";
        }

        if (age > AgeMax)
        {
            return $"Age above maximum ({age} > {AgeMax})";
        }

        return string.Empty;
    }

    private static string SalaryReason(double? salary)
    {
        if (salary is null)
        {
            return "Salary is not numeric";
        }

        if (salary.Value <= 0)
        {
            return "Salary must be > 0";
        }

        if (salary.Value < 1_000)
        {
            return $"Salary below minimum ({PythonCommaZero(salary.Value)} < 1,000)";
        }

        if (salary.Value > 10_000_000)
        {
            return $"Salary above maximum ({PythonCommaZero(salary.Value)} > 10,000,000)";
        }

        return string.Empty;
    }

    private static string PythonCommaZero(double value)
    {
        if (double.IsNaN(value))
        {
            return "nan";
        }

        if (double.IsPositiveInfinity(value))
        {
            return "inf";
        }

        if (double.IsNegativeInfinity(value))
        {
            return "-inf";
        }

        return value.ToString("#,##0", CultureInfo.InvariantCulture);
    }

    private static (string Comment, string Message)? DbDisabilityProblem(
        string disabilityRaw,
        DateOnly? disabilityDate,
        DateOnly? dob,
        DateOnly calcDate)
    {
        if (disabilityRaw.Length == 0)
        {
            return ("Disability date required for DB member", "Disability date is required when status is DB");
        }

        if (disabilityDate is null)
        {
            return ("Disability date invalid", "Disability date is not a valid date");
        }

        if (disabilityDate.Value > calcDate)
        {
            return ("Disability date is in the future", "Disability date is in the future");
        }

        if (dob is not null && disabilityDate.Value < dob.Value)
        {
            return ("Disability date before date of birth", "Disability date is before date of birth");
        }

        return null;
    }

    private static void RuleGender(RowCheck check, MemberChoiceOptions choices)
    {
        if (check.Gender.Length == 0)
        {
            check.Report("gender", "Gender is missing", "Gender is missing");
        }
        else if (!choices.Genders.Contains(check.Gender, StringComparer.Ordinal))
        {
            check.Report(
                "gender",
                $"Gender must be M or F (got '{check.Gender}')",
                "Gender must be M or F");
        }
    }

    private static void RuleDob(RowCheck check)
    {
        check.Dob = Coerce.ParseDate(check.Row.Dob);
        ApplyJudgement(check, "dob_flag", "dob", DobReason(check.Dob, check.CalcDate));
    }

    private static void RuleSalary(RowCheck check)
    {
        check.Salary = check.Row.Salary;
        ApplyJudgement(check, "sal_flag", "salary", SalaryReason(check.Salary));
    }

    private static void RuleStatus(RowCheck check, MemberChoiceOptions choices)
    {
        if (check.Status.Length == 0)
        {
            check.Report("status", "Status is missing", "Status is missing");
        }
        else if (!choices.Statuses.Contains(check.Status, StringComparer.Ordinal))
        {
            check.Report(
                "status",
                $"Invalid status ({check.Status})",
                "Invalid status — use A, DB, P, IH or S");
        }
    }

    private static void RuleDisability(RowCheck check)
    {
        var disabilityRaw = MemberText.PythonStrip(check.Row.DateOfDisability);
        var disabilityDate = disabilityRaw.Length > 0 ? Coerce.ParseDate(disabilityRaw) : null;
        if (check.Status == "DB")
        {
            var problem = DbDisabilityProblem(disabilityRaw, disabilityDate, check.Dob, check.CalcDate);
            if (problem is not null)
            {
                check.Report("date_of_disability", problem.Value.Comment, problem.Value.Message);
            }
        }
        else if (disabilityRaw.Length > 0 && disabilityDate is not null)
        {
            const string message = "Disability date present but status is not DB";
            check.Report(
                "date_of_disability",
                message,
                message,
                ValidationSeverity.Warning,
                investigate: false);
        }
    }

    private static void RuleCategories(RowCheck check)
    {
        foreach (var (field, label) in CategoryFields)
        {
            var value = field switch
            {
                "GlaCat" => check.Row.GlaCat,
                "FcCat" => check.Row.FcCat,
                "GipCat" => check.Row.GipCat,
                "TipCat" => check.Row.TipCat,
                _ => throw new ArgumentOutOfRangeException(nameof(field))
            };
            if (value is not int category)
            {
                continue;
            }

            if (category < CategoryMin || category > CategoryMax)
            {
                check.Report(
                    field,
                    $"{label} category invalid ({category}) - must be {CategoryMin}-{CategoryMax}",
                    $"{label} category must be {CategoryMin}-{CategoryMax}");
            }
            else if (check.ValidSet is not null && !check.ValidSet.Contains(category))
            {
                var message = $"{label} category {category} is not one of this scheme's categories";
                check.Report(field, message, message);
            }
        }
    }

    private static void RuleSaId(RowCheck check)
    {
        foreach (var message in SaIdWarnings(check.Row, check.Gender, check.Dob))
        {
            check.Report(
                "member_id",
                "[ID] " + message,
                message,
                ValidationSeverity.Warning,
                investigate: false);
        }
    }

    private static IReadOnlyList<string> SaIdWarnings(MemberRow row, string gender, DateOnly? dob)
    {
        if (!EnableSaIdChecks)
        {
            return [];
        }

        var memberId = MemberText.PythonStrip(row.MemberId);
        if (memberId.Length != 13 || !IsAsciiDigits(memberId))
        {
            return [];
        }

        var month = (memberId[2] - '0') * 10 + memberId[3] - '0';
        var day = (memberId[4] - '0') * 10 + memberId[5] - '0';
        if (month is < 1 or > 12 || day is < 1 or > 31)
        {
            return [];
        }

        var warnings = new List<string>();
        if (!IsLuhnValid(memberId))
        {
            warnings.Add("ID number fails its checksum");
        }

        if (dob is DateOnly dateOfBirth
            && (dateOfBirth.Year % 100 != (memberId[0] - '0') * 10 + memberId[1] - '0'
                || dateOfBirth.Month != month
                || dateOfBirth.Day != day))
        {
            warnings.Add("ID date of birth does not match the DOB column");
        }

        if (gender is "M" or "F")
        {
            var idGender = memberId[6] < '5' ? "F" : "M";
            if (idGender != gender)
            {
                warnings.Add("ID gender digit does not match the Gender column");
            }
        }

        return warnings;
    }

    private static void ApplyMasterFlags(
        IReadOnlyList<MemberRow> rows,
        CensusIdentity identity,
        List<ValidationIssue> issues)
    {
        var idGroups = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var pair in identity.IdOf)
        {
            AddIndex(idGroups, pair.Value, pair.Key);
        }

        var fingerprintGroups = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var pair in identity.FingerprintOf)
        {
            AddIndex(fingerprintGroups, pair.Value, pair.Key);
        }

        var verdicts = new Dictionary<int, (string Kind, int Count)>();
        foreach (var group in idGroups.Values)
        {
            if (group.Count > 1)
            {
                foreach (var rowIndex in group)
                {
                    verdicts[rowIndex] = ("DUPLICATE", group.Count);
                }
            }
        }

        foreach (var group in fingerprintGroups.Values)
        {
            if (group.Count < 2 || !group.Any(rowIndex => !identity.IdOf.ContainsKey(rowIndex)))
            {
                continue;
            }

            foreach (var rowIndex in group)
            {
                if (!verdicts.TryGetValue(rowIndex, out var current) || current.Kind != "DUPLICATE")
                {
                    verdicts.TryAdd(rowIndex, ("POSSIBLE", group.Count));
                }
            }
        }

        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (row.IsBlank())
            {
                continue;
            }

            verdicts.TryGetValue(index, out var verdict);
            var hasVerdict = verdict.Kind is "DUPLICATE" or "POSSIBLE";
            var needsInvestigation = identity.NeedsInvestigation.GetValueOrDefault(index);
            if (hasVerdict && verdict.Kind == "DUPLICATE")
            {
                row.MasterFlag = "DUPLICATE";
            }
            else if (hasVerdict && verdict.Kind == "POSSIBLE")
            {
                row.MasterFlag = needsInvestigation ? "Investigate" : "POSSIBLE DUPLICATE";
            }
            else
            {
                row.MasterFlag = needsInvestigation ? "Investigate" : string.Empty;
            }

            if (hasVerdict && verdict.Kind == "DUPLICATE")
            {
                var name = identity.NameOf.GetValueOrDefault(index);
                if (string.IsNullOrEmpty(name))
                {
                    name = identity.IdOf.GetValueOrDefault(index);
                }

                if (string.IsNullOrEmpty(name))
                {
                    name = "Member";
                }

                var message = $"{name} appears {verdict.Count} times";
                issues.Add(new ValidationIssue("members", "master_flag", index, message));
                row.Comment = row.Comment.Length > 0 ? row.Comment + " | " + message : message;
            }
            else if (hasVerdict && verdict.Kind == "POSSIBLE")
            {
                const string message = "Possible duplicate — ID missing on one side";
                issues.Add(new ValidationIssue("members", "master_flag", index, message, ValidationSeverity.Warning));
                row.Comment = row.Comment.Length > 0 ? row.Comment + " | " + message : message;
            }
        }
    }

    private static bool IsAsciiDigits(string value)
    {
        return value.All(character => character is >= '0' and <= '9');
    }

    private static void AddIndex(Dictionary<string, List<int>> groups, string key, int index)
    {
        if (!groups.TryGetValue(key, out var indices))
        {
            indices = [];
            groups.Add(key, indices);
        }

        indices.Add(index);
    }

    private static string PythonFloatText(double value)
    {
        if (double.IsNaN(value))
        {
            return "nan";
        }

        if (double.IsPositiveInfinity(value))
        {
            return "inf";
        }

        if (double.IsNegativeInfinity(value))
        {
            return "-inf";
        }

        var text = value.ToString("R", CultureInfo.InvariantCulture);
        if (text.Contains('E', StringComparison.Ordinal))
        {
            var exponentIndex = text.IndexOf('E');
            var exponent = int.Parse(text.AsSpan(exponentIndex + 1), CultureInfo.InvariantCulture);
            return text[..exponentIndex].ToLowerInvariant() + "e"
                + (exponent < 0 ? "-" : "+")
                + Math.Abs(exponent).ToString("00", CultureInfo.InvariantCulture);
        }

        return text.Contains('.', StringComparison.Ordinal) ? text : text + ".0";
    }

    private sealed class RowCheck(
        int index,
        MemberRow row,
        DateOnly calcDate,
        HashSet<int>? validSet,
        List<ValidationIssue> issues,
        string gender,
        string status)
    {
        public int Index { get; } = index;

        public MemberRow Row { get; } = row;

        public DateOnly CalcDate { get; } = calcDate;

        public HashSet<int>? ValidSet { get; } = validSet;

        public string Gender { get; } = gender;

        public string Status { get; } = status;

        public DateOnly? Dob { get; set; }

        public double? Salary { get; set; }

        public List<string> Parts { get; } = [];

        public bool NeedsInvestigation { get; private set; }

        public void Report(
            string field,
            string comment,
            string message,
            ValidationSeverity severity = ValidationSeverity.Error,
            bool investigate = true)
        {
            Parts.Add(comment);
            issues.Add(new ValidationIssue("members", field, Index, message, severity));
            if (investigate)
            {
                NeedsInvestigation = true;
            }
        }
    }

    private sealed class CensusIdentity
    {
        public Dictionary<int, string> IdOf { get; } = [];

        public Dictionary<int, string> FingerprintOf { get; } = [];

        public Dictionary<int, string> NameOf { get; } = [];

        public Dictionary<int, bool> NeedsInvestigation { get; } = [];

        public void Record(RowCheck check)
        {
            var memberId = MemberText.PythonStrip(check.Row.MemberId);
            if (memberId.Length > 0)
            {
                IdOf[check.Index] = memberId;
            }

            var name = MemberText.PythonStrip(check.Row.Name);
            NameOf[check.Index] = name;
            if (name.Length > 0
                && check.Gender is "M" or "F"
                && check.Dob is DateOnly dob
                && check.Salary is double salary)
            {
                FingerprintOf[check.Index] = $"{MemberText.PythonUpper(name)}|{check.Gender}|"
                    + $"{dob.DayNumber + 1}|{PythonFloatText(salary)}";
            }

            NeedsInvestigation[check.Index] = check.NeedsInvestigation;
        }
    }
}
