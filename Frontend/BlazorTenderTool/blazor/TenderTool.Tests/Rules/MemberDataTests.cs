#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Products;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;
using TenderTool.Domain.Validation;
using Xunit;

namespace TenderTool.Tests.Rules;

public sealed class MemberDataTests
{
    [Fact]
    public void MemberRowBlankPredicateIgnoresFlagsLineageAndComputedValues()
    {
        var blank = new MemberRow
        {
            DobFlag = "Allow",
            SalFlag = "Investigate",
            MasterFlag = "DUPLICATE",
            Comment = "note",
            MemberRowId = "row",
            RowOrigin = "manual_entry",
            Computed = new System.Text.Json.Nodes.JsonObject { ["x"] = 1 }
        };

        Assert.True(blank.IsBlank());
        Assert.False(new MemberRow { Salary = 0d }.IsBlank());
        Assert.False(new MemberRow { GlaCat = 0 }.IsBlank());
        Assert.False(new MemberRow { MaritalStatus = " Married " }.IsBlank());
    }

    [Fact]
    public void AgeCategoryAndLuhnHelpersMatchPythonBoundaries()
    {
        var asOf = new DateOnly(2026, 3, 1);
        Assert.Equal(15, MemberData.AgeOn(asOf, new DateOnly(2011, 3, 1)));
        Assert.Equal(14, MemberData.AgeOn(asOf, new DateOnly(2011, 3, 2)));
        Assert.Equal(75, MemberData.AgeOn(asOf, new DateOnly(1951, 3, 1)));
        Assert.Equal(74, MemberData.AgeOn(asOf, new DateOnly(1951, 3, 2)));

        Assert.True(MemberData.IsValidCategory(1000));
        Assert.True(MemberData.IsValidCategory("1,019"));
        Assert.False(MemberData.IsValidCategory(999));
        Assert.False(MemberData.IsValidCategory(1020));
        Assert.False(MemberData.IsValidCategory(1001.5d));
        Assert.False(MemberData.IsValidCategory("not a category"));
        Assert.False(MemberData.IsValidCategory(double.NaN));

        Assert.True(MemberData.IsLuhnValid("79927398713"));
        Assert.False(MemberData.IsLuhnValid("79927398714"));
    }

    [Fact]
    public void IdDerivationRestoresLeadingZeroAndResolvesDatesConservatively()
    {
        var calcDate = new DateOnly(2026, 3, 1);
        var femaleId = BuildId("800301", "0123");
        var female = MemberData.DeriveFromId(femaleId, calcDate)!;

        Assert.Equal(femaleId, female.CorrectedId);
        Assert.False(female.ZeroRestored);
        Assert.Equal("F", female.Gender);
        Assert.Equal(new DateOnly(1980, 3, 1), female.Dob);
        Assert.False(female.DobAmbiguous);

        var zeroYearId = BuildId("000101", "5123");
        var restored = MemberData.DeriveFromId(zeroYearId[1..], calcDate)!;
        Assert.Equal(zeroYearId, restored.CorrectedId);
        Assert.True(restored.ZeroRestored);
        Assert.Equal(new DateOnly(2000, 1, 1), restored.Dob);

        var leapId = BuildId("000229", "5123");
        Assert.Equal(
            new DateOnly(2000, 2, 29),
            MemberData.DeriveFromId(leapId, calcDate)!.Dob);

        var implausibleDate = MemberData.DeriveFromId(BuildId("260101", "5123"), calcDate)!;
        Assert.Equal("M", implausibleDate.Gender);
        Assert.Null(implausibleDate.Dob);
        Assert.True(implausibleDate.DobAmbiguous);

        var impossibleLeap = MemberData.DeriveFromId(BuildId("000231", "5123"), calcDate)!;
        Assert.Null(impossibleLeap.Dob);
        Assert.True(impossibleLeap.DobAmbiguous);

        Assert.Null(MemberData.DeriveFromId(femaleId[..^1] + "0", calcDate));
        Assert.Null(MemberData.DeriveFromId("123", calcDate));
        Assert.Null(MemberData.DeriveFromId("8000995123087", calcDate));
        Assert.Null(MemberData.DeriveFromId("80030151230x7", calcDate));

        var strippedControl = MemberData.DeriveFromId("\u001c" + femaleId, calcDate)!;
        Assert.Equal(femaleId, strippedControl.CorrectedId);
    }

    [Fact]
    public void IdDerivationRejectsOutOfDomainNonAsciiDigits()
    {
        Assert.Null(MemberData.DeriveFromId("\u06680\u06603\u06601\u06601\u06623087", new DateOnly(2026, 3, 1)));
    }

    [Fact]
    public void PythonWhitespaceTableStripsEveryEntryAtBothEnds()
    {
        // Independent expected output from the Python 3.10.5 isspace command.
        int[] codePoints =
        [
            0x9, 0xa, 0xb, 0xc, 0xd, 0x1c, 0x1d, 0x1e, 0x1f, 0x20, 0x85, 0xa0,
            0x1680, 0x2000, 0x2001, 0x2002, 0x2003, 0x2004, 0x2005, 0x2006,
            0x2007, 0x2008, 0x2009, 0x200a, 0x2028, 0x2029, 0x202f, 0x205f, 0x3000
        ];
        var calcDate = new DateOnly(2026, 3, 1);
        var memberId = BuildId("800301", "0123");
        foreach (var codePoint in codePoints)
        {
            var whitespace = char.ConvertFromUtf32(codePoint);
            Assert.Equal(memberId, MemberData.DeriveFromId(whitespace + memberId, calcDate)!.CorrectedId);
            Assert.Equal(memberId, MemberData.DeriveFromId(memberId + whitespace, calcDate)!.CorrectedId);
            Assert.True(new MemberRow
            {
                Name = whitespace,
                MemberId = whitespace,
                Gender = whitespace,
                Dob = whitespace,
                Status = whitespace,
                DateOfDisability = whitespace,
                MaritalStatus = whitespace
            }.IsBlank());

            var row = DuplicateRow(whitespace + "Twin" + whitespace, whitespace + memberId + whitespace);
            row.Gender = whitespace + "f" + whitespace;
            row.Status = whitespace + "a" + whitespace;
            var normalisations = MemberData.SuggestNormalisations([row], ChoiceReferenceFixture.MasterData());
            Assert.Equal("F", normalisations[new MemberSuggestionKey(0, "gender")].Proposed);
            Assert.Equal("A", normalisations[new MemberSuggestionKey(0, "status")].Proposed);
            var fixes = MemberData.SuggestIdFixes([row], calcDate);
            Assert.False(fixes.ContainsKey(new MemberSuggestionKey(0, "gender")));
            Assert.Equal("ILL HEALTH", MemberData.StatusKey(whitespace + "ill" + whitespace + "health" + whitespace));

            var twin = DuplicateRow("TWIN", "");
            twin.Gender = "F";
            var group = Assert.Single(MemberData.FindDuplicateGroups([row, twin]));
            Assert.Equal("POSSIBLE", group.Kind);
            Assert.Equal(new[] { 0, 1 }, group.Rows);
        }

        Assert.Null(MemberData.DeriveFromId(null, calcDate));
        Assert.Equal(string.Empty, MemberData.StatusKey(null));
        Assert.False(new MemberRow { Name = "\u200b" }.IsBlank());
        Assert.Null(MemberData.DeriveFromId("\u200b" + memberId, calcDate));
    }

    [Fact]
    public void PythonUppercaseTableExpandsEveryEntryToThePythonString()
    {
        // Independent expected output from the Python 3.10.5 multi-character upper command.
        (int CodePoint, string Expected)[] expansions =
        [
            (0x00df, "\u0053\u0053"),
            (0x0149, "\u02bc\u004e"),
            (0x01f0, "\u004a\u030c"),
            (0x0390, "\u0399\u0308\u0301"),
            (0x03b0, "\u03a5\u0308\u0301"),
            (0x0587, "\u0535\u0552"),
            (0x1e96, "\u0048\u0331"),
            (0x1e97, "\u0054\u0308"),
            (0x1e98, "\u0057\u030a"),
            (0x1e99, "\u0059\u030a"),
            (0x1e9a, "\u0041\u02be"),
            (0x1f50, "\u03a5\u0313"),
            (0x1f52, "\u03a5\u0313\u0300"),
            (0x1f54, "\u03a5\u0313\u0301"),
            (0x1f56, "\u03a5\u0313\u0342"),
            (0x1f80, "\u1f08\u0399"),
            (0x1f81, "\u1f09\u0399"),
            (0x1f82, "\u1f0a\u0399"),
            (0x1f83, "\u1f0b\u0399"),
            (0x1f84, "\u1f0c\u0399"),
            (0x1f85, "\u1f0d\u0399"),
            (0x1f86, "\u1f0e\u0399"),
            (0x1f87, "\u1f0f\u0399"),
            (0x1f88, "\u1f08\u0399"),
            (0x1f89, "\u1f09\u0399"),
            (0x1f8a, "\u1f0a\u0399"),
            (0x1f8b, "\u1f0b\u0399"),
            (0x1f8c, "\u1f0c\u0399"),
            (0x1f8d, "\u1f0d\u0399"),
            (0x1f8e, "\u1f0e\u0399"),
            (0x1f8f, "\u1f0f\u0399"),
            (0x1f90, "\u1f28\u0399"),
            (0x1f91, "\u1f29\u0399"),
            (0x1f92, "\u1f2a\u0399"),
            (0x1f93, "\u1f2b\u0399"),
            (0x1f94, "\u1f2c\u0399"),
            (0x1f95, "\u1f2d\u0399"),
            (0x1f96, "\u1f2e\u0399"),
            (0x1f97, "\u1f2f\u0399"),
            (0x1f98, "\u1f28\u0399"),
            (0x1f99, "\u1f29\u0399"),
            (0x1f9a, "\u1f2a\u0399"),
            (0x1f9b, "\u1f2b\u0399"),
            (0x1f9c, "\u1f2c\u0399"),
            (0x1f9d, "\u1f2d\u0399"),
            (0x1f9e, "\u1f2e\u0399"),
            (0x1f9f, "\u1f2f\u0399"),
            (0x1fa0, "\u1f68\u0399"),
            (0x1fa1, "\u1f69\u0399"),
            (0x1fa2, "\u1f6a\u0399"),
            (0x1fa3, "\u1f6b\u0399"),
            (0x1fa4, "\u1f6c\u0399"),
            (0x1fa5, "\u1f6d\u0399"),
            (0x1fa6, "\u1f6e\u0399"),
            (0x1fa7, "\u1f6f\u0399"),
            (0x1fa8, "\u1f68\u0399"),
            (0x1fa9, "\u1f69\u0399"),
            (0x1faa, "\u1f6a\u0399"),
            (0x1fab, "\u1f6b\u0399"),
            (0x1fac, "\u1f6c\u0399"),
            (0x1fad, "\u1f6d\u0399"),
            (0x1fae, "\u1f6e\u0399"),
            (0x1faf, "\u1f6f\u0399"),
            (0x1fb2, "\u1fba\u0399"),
            (0x1fb3, "\u0391\u0399"),
            (0x1fb4, "\u0386\u0399"),
            (0x1fb6, "\u0391\u0342"),
            (0x1fb7, "\u0391\u0342\u0399"),
            (0x1fbc, "\u0391\u0399"),
            (0x1fc2, "\u1fca\u0399"),
            (0x1fc3, "\u0397\u0399"),
            (0x1fc4, "\u0389\u0399"),
            (0x1fc6, "\u0397\u0342"),
            (0x1fc7, "\u0397\u0342\u0399"),
            (0x1fcc, "\u0397\u0399"),
            (0x1fd2, "\u0399\u0308\u0300"),
            (0x1fd3, "\u0399\u0308\u0301"),
            (0x1fd6, "\u0399\u0342"),
            (0x1fd7, "\u0399\u0308\u0342"),
            (0x1fe2, "\u03a5\u0308\u0300"),
            (0x1fe3, "\u03a5\u0308\u0301"),
            (0x1fe4, "\u03a1\u0313"),
            (0x1fe6, "\u03a5\u0342"),
            (0x1fe7, "\u03a5\u0308\u0342"),
            (0x1ff2, "\u1ffa\u0399"),
            (0x1ff3, "\u03a9\u0399"),
            (0x1ff4, "\u038f\u0399"),
            (0x1ff6, "\u03a9\u0342"),
            (0x1ff7, "\u03a9\u0342\u0399"),
            (0x1ffc, "\u03a9\u0399"),
            (0xfb00, "\u0046\u0046"),
            (0xfb01, "\u0046\u0049"),
            (0xfb02, "\u0046\u004c"),
            (0xfb03, "\u0046\u0046\u0049"),
            (0xfb04, "\u0046\u0046\u004c"),
            (0xfb05, "\u0053\u0054"),
            (0xfb06, "\u0053\u0054"),
            (0xfb13, "\u0544\u0546"),
            (0xfb14, "\u0544\u0535"),
            (0xfb15, "\u0544\u053b"),
            (0xfb16, "\u054e\u0546"),
            (0xfb17, "\u0544\u053d")
        ];
        Assert.Equal(102, expansions.Length);
        foreach (var (codePoint, expected) in expansions)
        {
            var input = char.ConvertFromUtf32(codePoint);
            Assert.Equal(expected, MemberData.StatusKey(input));
            Assert.Equal("A" + expected + "Z", MemberData.StatusKey("a" + input + "z"));
            var group = Assert.Single(MemberData.FindDuplicateGroups(
                [DuplicateRow(input, ""), DuplicateRow(expected, "")]));
            Assert.Equal("POSSIBLE", group.Kind);
            Assert.Equal(new[] { 0, 1 }, group.Rows);
        }

        Assert.Equal("\U00010400", MemberData.StatusKey("\U00010428"));
    }

    [Fact]
    public void SuggestionsNormalizeValuesAndPreferVerifiedIdFixesWithoutMutation()
    {
        var rows = new List<MemberRow>
        {
            new() { Name = "First", Gender = " m ", Status = "active" },
            new() { Name = "Second", Gender = "Female", Status = "disability" },
            new()
            {
                DobFlag = "Allow",
                MemberRowId = "padding",
                Computed = new System.Text.Json.Nodes.JsonObject { ["x"] = true }
            },
            new()
            {
                Name = "Third",
                MemberId = BuildId("800301", "0123"),
                Gender = " m ",
                Dob = "not a date",
                Status = "active"
            }
        };
        var originalGender = rows[3].Gender;
        var originalDob = rows[3].Dob;

        var normalisations = MemberData.SuggestNormalisations(rows, ChoiceReferenceFixture.MasterData());
        Assert.Equal("M", normalisations[new MemberSuggestionKey(0, "gender")].Proposed);
        Assert.Equal(MemberData.RuleGenderCase, normalisations[new MemberSuggestionKey(0, "gender")].Reason);
        Assert.Equal("F", normalisations[new MemberSuggestionKey(1, "gender")].Proposed);
        Assert.Equal(MemberData.RuleGenderWord, normalisations[new MemberSuggestionKey(1, "gender")].Rule);
        Assert.Equal("DB", normalisations[new MemberSuggestionKey(1, "status")].Proposed);
        Assert.False(normalisations.ContainsKey(new MemberSuggestionKey(2, "gender")));

        var fixes = MemberData.SuggestFixes(rows, new DateOnly(2026, 3, 1), ChoiceReferenceFixture.MasterData());
        var idGender = fixes[new MemberSuggestionKey(3, "gender")];
        Assert.Equal("F", idGender.Proposed);
        Assert.Equal("Derived from ID number, checksum verified", idGender.Reason);
        Assert.Equal("01/03/1980", fixes[new MemberSuggestionKey(3, "dob")].Proposed);
        Assert.Equal("A", fixes[new MemberSuggestionKey(3, "status")].Proposed);
        Assert.Equal(originalGender, rows[3].Gender);
        Assert.Equal(originalDob, rows[3].Dob);

        Assert.Equal(
            "ILL HEALTH",
            MemberData.StatusKey(" ill-health__ "));
    }

    [Fact]
    public void DuplicateGroupsPreserveExactIdPrecedenceAndPossibleMatches()
    {
        var rows = new[]
        {
            DuplicateRow("Twin", "same-id"),
            DuplicateRow("Twin", "same-id"),
            DuplicateRow(" twin ", ""),
            DuplicateRow("Another", ""),
            DuplicateRow(" another ", "other-id"),
            new MemberRow()
        };

        var groups = MemberData.FindDuplicateGroups(rows);

        Assert.Equal(2, groups.Count);
        Assert.Equal("DUPLICATE", groups[0].Kind);
        Assert.Equal(new[] { 0, 1 }, groups[0].Rows);
        Assert.Equal("POSSIBLE", groups[1].Kind);
        Assert.Equal(new[] { 3, 4 }, groups[1].Rows);
        Assert.True(rows[^1].IsBlank());
    }

    [Fact]
    public void DuplicateFingerprintsUsePythonUnicodeUppercaseExpansion()
    {
        var rows = new[]
        {
            DuplicateRow("Straße", ""),
            DuplicateRow("STRASSE", ""),
            DuplicateRow("\ufb03", ""),
            DuplicateRow("FFI", "")
        };

        var groups = MemberData.FindDuplicateGroups(rows);

        Assert.Equal(2, groups.Count);
        Assert.Equal("POSSIBLE", groups[0].Kind);
        Assert.Equal(new[] { 0, 1 }, groups[0].Rows);
        Assert.Equal("POSSIBLE", groups[1].Kind);
        Assert.Equal(new[] { 2, 3 }, groups[1].Rows);
    }

    [Fact]
    public void CensusValidationMatchesPythonUserVisibleMessages()
    {
        var calcDate = new DateOnly(2026, 4, 1);
        var validCodes = new[] { 1000, 1001, 1002 };
        var cases = new (MemberRow Row, string Field, string Message, string Comment, ValidationSeverity Severity)[]
        {
            (CensusRow(gender: ""), "gender", "Gender is missing", "Gender is missing", ValidationSeverity.Error),
            (CensusRow(gender: "Q"), "gender", "Gender must be M or F", "Gender must be M or F (got 'Q')", ValidationSeverity.Error),
            (CensusRow(dob: ""), "dob", "DOB invalid or missing", "DOB invalid or missing", ValidationSeverity.Error),
            (CensusRow(dob: "2026-04-01"), "dob", "DOB is today or in the future", "DOB is today or in the future", ValidationSeverity.Error),
            (CensusRow(dob: "2016-04-01"), "dob", "Age below minimum (10 < 15)", "Age below minimum (10 < 15)", ValidationSeverity.Error),
            (CensusRow(dob: "1950-04-01"), "dob", "Age above maximum (76 > 75)", "Age above maximum (76 > 75)", ValidationSeverity.Error),
            (CensusRow(salary: null), "salary", "Salary is not numeric", "Salary is not numeric", ValidationSeverity.Error),
            (CensusRow(salary: 0), "salary", "Salary must be > 0", "Salary must be > 0", ValidationSeverity.Error),
            (CensusRow(salary: 999), "salary", "Salary below minimum (999 < 1,000)", "Salary below minimum (999 < 1,000)", ValidationSeverity.Error),
            (CensusRow(salary: 10_000_001), "salary", "Salary above maximum (10,000,001 > 10,000,000)", "Salary above maximum (10,000,001 > 10,000,000)", ValidationSeverity.Error),
            (CensusRow(status: ""), "status", "Status is missing", "Status is missing", ValidationSeverity.Error),
            (CensusRow(status: "Q"), "status", "Invalid status — use A, DB, P, IH or S", "Invalid status (Q)", ValidationSeverity.Error),
            (CensusRow(status: "DB"), "date_of_disability", "Disability date is required when status is DB", "Disability date required for DB member", ValidationSeverity.Error),
            (CensusRow(status: "DB", dateOfDisability: "nope"), "date_of_disability", "Disability date is not a valid date", "Disability date invalid", ValidationSeverity.Error),
            (CensusRow(status: "DB", dateOfDisability: "2026-04-04"), "date_of_disability", "Disability date is in the future", "Disability date is in the future", ValidationSeverity.Error),
            (CensusRow(status: "DB", dateOfDisability: "1980-01-01"), "date_of_disability", "Disability date is before date of birth", "Disability date before date of birth", ValidationSeverity.Error),
            (CensusRow(dateOfDisability: "2025-01-01"), "date_of_disability", "Disability date present but status is not DB", "Disability date present but status is not DB", ValidationSeverity.Warning),
            (CensusRow(glaCat: 1020), "GlaCat", "GLA category must be 1000-1019", "GLA category invalid (1020) - must be 1000-1019", ValidationSeverity.Error),
            (CensusRow(glaCat: 1010), "GlaCat", "GLA category 1010 is not one of this scheme's categories", "GLA category 1010 is not one of this scheme's categories", ValidationSeverity.Error),
            (CensusRow(memberId: BuildId("860401", "5123", goodChecksum: false)), "member_id", "ID number fails its checksum", "[ID] ID number fails its checksum", ValidationSeverity.Warning),
            (CensusRow(memberId: BuildId("860401", "0123")), "member_id", "ID gender digit does not match the Gender column", "[ID] ID gender digit does not match the Gender column", ValidationSeverity.Warning),
            (CensusRow(memberId: BuildId("850401", "5123")), "member_id", "ID date of birth does not match the DOB column", "[ID] ID date of birth does not match the DOB column", ValidationSeverity.Warning)
        };

        foreach (var testCase in cases)
        {
            var issues = MemberData.ValidateCensus([testCase.Row], calcDate, ChoiceReferenceFixture.MasterData(), validCodes);
            var issue = Assert.Single(issues);
            Assert.Equal(testCase.Field, issue.Field);
            Assert.Equal(testCase.Message, issue.Message);
            Assert.Equal(testCase.Severity, issue.Severity);
            Assert.Equal(testCase.Comment, testCase.Row.Comment);
        }
    }

    [Fact]
    public void CensusValidationPreservesRuleAndDuplicateOrderingAndFlags()
    {
        var rows = new[]
        {
            CensusRow(name: "Exact A", memberId: "same-id"),
            CensusRow(name: "Exact B", memberId: "same-id", gender: "X"),
            CensusRow(name: "Synthetic Twin", memberId: ""),
            CensusRow(name: "synthetic twin ", memberId: "one-id"),
            new MemberRow
            {
                DobFlag = "Allow",
                SalFlag = "allow",
                MasterFlag = "stale",
                Comment = "stale"
            }
        };

        var issues = MemberData.ValidateCensus(rows, new DateOnly(2026, 4, 1), ChoiceReferenceFixture.MasterData());

        Assert.Equal(
            new[] { "gender", "master_flag", "master_flag", "master_flag", "master_flag" },
            issues.Select(issue => issue.Field));
        Assert.Equal("Gender must be M or F", issues[0].Message);
        Assert.Equal("Exact A appears 2 times", issues[1].Message);
        Assert.Equal("Exact B appears 2 times", issues[2].Message);
        Assert.Equal("Possible duplicate — ID missing on one side", issues[3].Message);
        Assert.Equal("Possible duplicate — ID missing on one side", issues[4].Message);
        Assert.Equal("DUPLICATE", rows[0].MasterFlag);
        Assert.Equal("DUPLICATE", rows[1].MasterFlag);
        Assert.Equal("POSSIBLE DUPLICATE", rows[2].MasterFlag);
        Assert.Equal("POSSIBLE DUPLICATE", rows[3].MasterFlag);
        Assert.Equal("Exact A appears 2 times", rows[0].Comment);
        Assert.Equal("Gender must be M or F (got 'X') | Exact B appears 2 times", rows[1].Comment);
        Assert.Equal("Possible duplicate — ID missing on one side", rows[2].Comment);
        Assert.Equal("Possible duplicate — ID missing on one side", rows[3].Comment);
        Assert.True(rows[4].IsBlank());
        Assert.Equal("Allow", rows[4].DobFlag);
        Assert.Equal("allow", rows[4].SalFlag);
        Assert.Equal(string.Empty, rows[4].MasterFlag);
        Assert.Equal(string.Empty, rows[4].Comment);
    }

    [Fact]
    public void CensusValidationKeepsPossibleVerdictForFingerprintOverlappingExactDuplicate()
    {
        var rows = new[]
        {
            CensusRow(name: "Synthetic Twin", memberId: "same-id"),
            CensusRow(name: "synthetic twin ", memberId: "same-id"),
            CensusRow(name: "SYNTHETIC TWIN", memberId: "")
        };

        var extractedGroups = MemberData.FindDuplicateGroups(rows);
        Assert.Single(extractedGroups);
        Assert.Equal("DUPLICATE", extractedGroups[0].Kind);
        Assert.Equal(new[] { 0, 1 }, extractedGroups[0].Rows);

        var issues = MemberData.ValidateCensus(rows, new DateOnly(2026, 4, 1), ChoiceReferenceFixture.MasterData());

        Assert.Equal(
            new[]
            {
                "Synthetic Twin appears 2 times",
                "synthetic twin appears 2 times",
                "Possible duplicate — ID missing on one side"
            },
            issues.Select(issue => issue.Message));
        Assert.Equal("DUPLICATE", rows[0].MasterFlag);
        Assert.Equal("DUPLICATE", rows[1].MasterFlag);
        Assert.Equal("POSSIBLE DUPLICATE", rows[2].MasterFlag);
        Assert.Equal("Possible duplicate — ID missing on one side", rows[2].Comment);
    }

    [Fact]
    public void CensusValidationKeepsAllowStickyAndRejectsNonAsciiSaIdDigits()
    {
        var allowed = CensusRow(dob: "not a date", salary: 0, dobFlag: " ALLOW ", salFlag: "allow");

        var allowedIssues = MemberData.ValidateCensus([allowed], new DateOnly(2026, 4, 1), ChoiceReferenceFixture.MasterData());

        Assert.Equal(new[] { "DOB invalid or missing", "Salary must be > 0" }, allowedIssues.Select(issue => issue.Message));
        Assert.All(allowedIssues, issue => Assert.Equal(ValidationSeverity.Warning, issue.Severity));
        Assert.Equal("Allow", allowed.DobFlag);
        Assert.Equal("Allow", allowed.SalFlag);
        Assert.Equal("[Allowed] DOB invalid or missing | [Allowed] Salary must be > 0", allowed.Comment);
        Assert.Equal(string.Empty, allowed.MasterFlag);

        var nonAsciiId = CensusRow(memberId: "800301\u0660123083");
        Assert.Empty(MemberData.ValidateCensus([nonAsciiId], new DateOnly(2026, 4, 1), ChoiceReferenceFixture.MasterData()));
        Assert.Equal(string.Empty, nonAsciiId.Comment);
    }

    [Fact]
    public void MemberSheetsMatchPythonDefinitionsAndCopyMasterRowsIndependently()
    {
        var book = MemberData.NewMemberBook();
        Assert.Equal(
            new[]
            {
                "Member Data",
                "Member Data - GLA",
                "Member Data - FC",
                "Member Data - GIP",
                "Member Data - TIP",
                "Member Data - SP"
            },
            MemberData.AllSheets);
        Assert.All(MemberData.AllSheets, sheet => Assert.Empty(book.GetSheetRows(sheet)));
        Assert.Equal(16, MemberData.ColumnsFor("Member Data").Count);
        Assert.Equal("Member Name", MemberData.ColumnsFor("unknown").First().Header);
        Assert.Equal(25, MemberData.ColumnsFor("Member Data - GLA").Count);
        Assert.Equal(13, MemberData.ColumnsFor("Member Data - FC").Count);
        Assert.Equal(
            MemberData.ColumnsFor("Member Data - GIP"),
            MemberData.ColumnsFor("Member Data - TIP"));
        Assert.Equal(14, MemberData.ColumnsFor("Member Data - SP").Count);

        var married = CensusRow(name: "Synthetic Married", memberId: "member-1");
        married.MaritalStatus = " yes ";
        married.GlaCat = 1000;
        married.FcCat = 1001;
        married.Computed["source"] = "master";
        var unmarried = CensusRow(name: "Synthetic Unmarried", memberId: "member-2");
        unmarried.GlaCat = 1002;
        var db = CensusRow(name: "Synthetic DB", memberId: "member-3", status: " db ");
        db.MaritalStatus = "MARRIED";
        var disabledDate = CensusRow(name: "Synthetic Disability", memberId: "member-4");
        disabledDate.DateOfDisability = "2025-01-01";
        disabledDate.MaritalStatus = "M";
        var blank = new MemberRow();
        var masterRows = new[] { married, unmarried, db, disabledDate, blank };

        Assert.True(MemberData.IsDb(db));
        Assert.True(MemberData.IsDb(disabledDate));
        Assert.False(MemberData.IsDb(married));
        Assert.True(MemberData.IsMarried(married));
        Assert.True(MemberData.IsMarried(new MemberRow { MaritalStatus = " cus md " }));
        Assert.False(MemberData.IsMarried(unmarried));
        Assert.Equal(1001, MemberData.FamilyCategory(married, "FC"));
        Assert.Equal(1000, MemberData.FamilyCategory(married, "SP"));
        Assert.Equal(1000, MemberData.FamilyCategory(married, "unknown"));
        Assert.Equal(new[] { married, unmarried }, MemberData.DeriveMembers(masterRows, "GLA"));
        Assert.Equal(new[] { married }, MemberData.DeriveMembers(masterRows, "SP"));

        book.SetSheetRows(MemberData.MasterSheet, masterRows);
        Assert.Equal(
            new[] { "GLA", "SP" },
            MemberData.CopyMasterToSheets(book, ["SP", "GLA", "GLA", "unknown"]));
        var glaCopy = book.GetSheetRows("Member Data - GLA")[0];
        var spCopy = Assert.Single(book.GetSheetRows("Member Data - SP"));
        Assert.Equal(2, book.GetSheetRows("Member Data - GLA").Count);
        Assert.Equal(1000, glaCopy.CategoryFlag);
        Assert.Equal(1000, spCopy.CategoryFlag);
        Assert.Equal(MemberLineage.RowOriginLegacyBaseline, married.RowOrigin);
        Assert.False(string.IsNullOrEmpty(married.MemberRowId));
        Assert.Equal(married.MemberRowId, glaCopy.ParentMemberRowId);
        Assert.Equal(MemberLineage.RowOriginMasterDerived, glaCopy.RowOrigin);
        Assert.NotSame(married, glaCopy);

        glaCopy.Name = "Edited copy";
        glaCopy.Computed["source"] = "copy";
        Assert.Equal("Synthetic Married", married.Name);
        Assert.Equal("master", married.Computed["source"]!.GetValue<string>());

        var bookCopy = book.Copy();
        var copiedRow = Assert.Single(bookCopy.GetSheetRows("Member Data - SP"));
        Assert.NotSame(spCopy, copiedRow);
        copiedRow.Name = "Edited book copy";
        Assert.Equal("Synthetic Married", spCopy.Name);
    }

    [Fact]
    public void CustomNraValidationRequiresOverrideOnlyForActiveCustomBenefits()
    {
        var categories = new CategorySet();
        var first = categories.Add()!;
        var second = categories.Add()!;
        var third = categories.Add()!;
        var quote = new Quote("Synthetic NRA");
        quote.SetAllocated("GLA", first.Id, true);
        quote.SetAllocated("GLA", second.Id, true);
        quote.SetAllocated("GLA", third.Id, true);
        quote.SetBenefit("GLA", first.Id, new GlaCategory { NraText = " Custom " });
        quote.SetBenefit("GLA", second.Id, new GlaCategory { Nra = 65 });

        quote.Members.SetSheetRows(
            "Member Data - GLA",
            [
                new MemberRow { Name = "Missing NRA", CategoryFlag = first.Id.Value },
                new MemberRow { Name = "Provided NRA", CategoryFlag = first.Id.Value, Nra = 65 },
                new MemberRow { Name = "Fixed NRA", CategoryFlag = second.Id.Value },
                new MemberRow { Name = "Missing benefit", CategoryFlag = third.Id.Value },
                new MemberRow { Name = "Stale category", CategoryFlag = 1010 }
            ]);

        var issues = MemberData.ValidateCustomNra(quote, categories);

        var issue = Assert.Single(issues);
        Assert.Equal("members", issue.Area);
        Assert.Equal("nra", issue.Field);
        Assert.Equal(0, issue.Index);
        Assert.Equal(
            "GLA category 1000 has Custom NRA selected - this member's own NRA is required.",
            issue.Message);
        Assert.Equal(ValidationSeverity.Error, issue.Severity);
    }

    [Fact]
    public void FcCoveredPopulationStatsUseResolvedNraDeferredAgeAndSalaryDenominator()
    {
        var calcDate = new DateOnly(2026, 4, 1);
        var category = new CategoryId(1000);
        var quote = new Quote(
            "Synthetic FC",
            scheme: new Scheme { Details = new SchemeDetails { CalculationDate = calcDate } });
        quote.SetAllocated("FC", category, true);
        quote.SetBenefit(
            "FC",
            category,
            new FcCategory
            {
                NraText = "Custom",
                DeferredRetirals = true,
                DeferredRetirementAge = 67
            });
        quote.Members.SetSheetRows(
            "Member Data - FC",
            [
                FcRow("Male covered", "M", "1966-04-01", 50_000, "A", 65),
                FcRow("Female deferred", "F", "1960-04-01", 150_000, "A", 65),
                FcRow("Above deferred age", "M", "1958-04-01", 300_000, "A", 65),
                FcRow("DB uses NRA", "M", "1960-04-01", 200_000, "DB", 65),
                FcRow("Blank salary counts", "F", "1966-04-01", null, "DB", 65)
            ]);

        var stats = MemberData.FcCoveredPopulationStats(quote);

        Assert.Equal(1d / 3, stats.ProportionMales);
        Assert.Equal(200_000d / 3, stats.AverageAnnualSalary);

        var noDateQuote = new Quote("No calculation date");
        Assert.Null(MemberData.FcCoveredPopulationStats(noDateQuote).ProportionMales);
        Assert.Null(MemberData.FcCoveredPopulationStats(noDateQuote).AverageAnnualSalary);
        Assert.Null(MemberData.FcCoveredPopulationStats(new Quote(
            "No covered rows",
            scheme: new Scheme { Details = new SchemeDetails { CalculationDate = calcDate } }))
            .ProportionMales);
    }

    private static MemberRow CensusRow(
        string name = "Synthetic Matrix",
        string memberId = "SYNM00001",
        string gender = "M",
        string dob = "1986-04-01",
        double? salary = 250_000,
        string status = "A",
        string dateOfDisability = "",
        int? glaCat = null,
        string dobFlag = "",
        string salFlag = "")
    {
        return new MemberRow
        {
            Name = name,
            MemberId = memberId,
            Gender = gender,
            Dob = dob,
            Salary = salary,
            Status = status,
            DateOfDisability = dateOfDisability,
            GlaCat = glaCat,
            DobFlag = dobFlag,
            SalFlag = salFlag
        };
    }

    private static MemberRow FcRow(
        string name,
        string gender,
        string dob,
        double? salary,
        string status,
        int nra)
    {
        return new MemberRow
        {
            Name = name,
            Gender = gender,
            Dob = dob,
            Salary = salary,
            Status = status,
            FcCat = 1000,
            Nra = nra
        };
    }

    private static MemberRow DuplicateRow(string name, string memberId)
    {
        return new MemberRow
        {
            Name = name,
            MemberId = memberId,
            Gender = "M",
            Dob = "01/03/1980",
            Salary = 52000d
        };
    }

    private static string BuildId(string yymmdd, string genderDigits, bool goodChecksum = true)
    {
        var baseId = yymmdd + genderDigits + "08";
        var total = 0;
        var digits = baseId + "0";
        for (var index = digits.Length - 1; index >= 0; index--)
        {
            var digit = digits[index] - '0';
            var reverseIndex = digits.Length - 1 - index;
            if (reverseIndex % 2 == 1)
            {
                digit *= 2;
                if (digit > 9)
                {
                    digit -= 9;
                }
            }

            total += digit;
        }

        var checkDigit = (10 - total % 10) % 10;
        if (!goodChecksum)
        {
            checkDigit = (checkDigit + 1) % 10;
        }

        return baseId + checkDigit.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
