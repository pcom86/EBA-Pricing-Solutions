#nullable enable

using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using TenderTool.Application.Import;
using TenderTool.Application.Members;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Tests.Rules;

namespace TenderTool.Tests.Import;

public sealed class CheckerPackageTests
{
    [Fact]
    public async Task MemberDecisionsAndDuplicateRemovalSurviveReloadAndAreRedacted()
    {
        var products = CtrExportTestData.CreateProducts();
        var state = new AppState(products);
        state.Scheme = state.Scheme with
        {
            Details = state.Scheme.Details with { CalculationDate = new DateOnly(2026, 3, 1) }
        };
        const string id = "TEST-ID-NOT-A-PERSON";
        const string replacementId = "TEST-ID-REPLACED";
        var syntheticDigits = new string('0', 13);
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet,
        [
            new MemberRow { Name = "First", MemberId = id, Gender = "male", Status = "active" },
            new MemberRow { Name = "Second", MemberId = id, Gender = "female" }
        ]);
        var editor = new MemberSheetEditor(state);
        var cleanup = new MemberCleanup(state, ChoiceReferenceFixture.MasterData(), editor);
        var (suggestions, duplicates) = cleanup.Preview(MemberData.MasterSheet);
        var accepted = suggestions.Keys.Where(key => key.RowIndex == 0 && key.Field == "gender").ToArray();
        Assert.Contains(accepted, key => key.Field == "gender");
        Assert.Contains(suggestions.Keys, key => key.RowIndex == 1);
        cleanup.Apply(MemberData.MasterSheet, suggestions, accepted, [duplicates[0].Rows[1]]);
        var lineage = state.ActiveQuote.Members.Lineage!;
        MemberLineage.AppendChangeEvent(lineage, MemberData.MasterSheet,
            state.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet)[0].MemberRowId,
            "member_id", JsonValue.Create(id), JsonValue.Create(replacementId));
        MemberLineage.AppendChangeEvent(lineage, MemberData.MasterSheet,
            state.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet)[0].MemberRowId,
            "name", JsonValue.Create(syntheticDigits), JsonValue.Create("Synthetic"));

        var persistence = new StatePersistence(products);
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        var first = ReviewSheet(restored, products, 2);
        var second = ReviewSheet(restored, products, 2);
        Assert.Equal(first, second);
        Assert.Contains("suggestion decision", first);
        Assert.Contains("accepted", first);
        Assert.Contains("rejected", first);
        Assert.Contains("status", first);
        Assert.Contains("gender", first);
        Assert.Contains("duplicate row removed", first);
        Assert.Contains("CTR row 3", first);
        Assert.Contains("[redacted ID]", first);
        Assert.DoesNotContain(id, first);
        Assert.DoesNotContain(replacementId, first);
        Assert.DoesNotContain(syntheticDigits, first);
        var workbookText = ReviewWorkbookText(restored, products);
        Assert.DoesNotContain(id, workbookText);
        Assert.DoesNotContain(replacementId, workbookText);
        Assert.DoesNotContain(syntheticDigits, workbookText);
        Assert.True(first.IndexOf("accepted", StringComparison.Ordinal)
            < first.IndexOf("rejected", StringComparison.Ordinal));
        Assert.True(first.IndexOf("rejected", StringComparison.Ordinal)
            < first.IndexOf("duplicate row removed", StringComparison.Ordinal));
    }

    [Fact]
    public void PackageIncludesActualCtrMetadataFindingsAndNoPricingResults()
    {
        var products = CtrExportTestData.CreateProducts();
        var state = new AppState(products);
        state.Scheme = state.Scheme with
        {
            Details = state.Scheme.Details with { SchemeName = "Synthetic Scheme", Doer = "Preparer", Checker = "Reviewer" }
        };
        var category = state.AddCategory("Staff")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);
        var benefit = state.ActiveQuote.Benefit("GLA", category.Id)!;
        CtrExportTestData.SetQuoteField(benefit, "cover_type", ProductFieldValue.FromText("Flat"));
        CtrExportTestData.SetQuoteField(benefit, "benefit_multiple", ProductFieldValue.FromNumber(9m));
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [new MemberRow { Name = "Synthetic" }]);
        var package = Builder(products).Current(state);
        using var archive = new ZipArchive(new MemoryStream(package.Content), ZipArchiveMode.Read);
        Assert.Equal(2, archive.Entries.Count);
        Assert.Contains(archive.Entries, entry => entry.Name.EndsWith(".ctr", StringComparison.Ordinal));
        var ctrSheet = ReadCtrSheet(archive);
        Assert.Contains("Flat", ctrSheet);
        Assert.DoesNotContain("r=\"U4\"", ctrSheet);
        var summary = ReadSheet(archive, 1);
        var changes = ReadSheet(archive, 2);
        var findings = ReadSheet(archive, 3);
        Assert.Contains("Synthetic Scheme", summary);
        Assert.Contains("Quote 1", summary);
        Assert.Contains("Preparer", summary);
        Assert.Contains("Reviewer", summary);
        Assert.Contains("GLA", summary);
        Assert.Contains("1000", summary);
        Assert.Contains("Staff", summary);
        Assert.Contains("Pricing results", summary);
        Assert.Contains("Not included", summary);
        Assert.Contains("No recorded changes", changes);
        Assert.Contains("calculation date is missing", findings);
        Assert.DoesNotContain(">9<", summary);
        Assert.Equal("", state.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet)[0].MasterFlag);
    }

    [Fact]
    public void MemberFindingsAreReportedWithoutMutatingTheExportedCensus()
    {
        var products = CtrExportTestData.CreateProducts();
        var state = new AppState(products);
        state.Scheme = state.Scheme with
        {
            Details = state.Scheme.Details with { CalculationDate = new DateOnly(2026, 3, 1) }
        };
        var member = new MemberRow { Name = "Synthetic", Gender = "invalid" };
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [member]);
        var findings = ReviewSheet(state, products, 3);
        Assert.Contains("Member Data", findings);
        Assert.Contains("gender", findings, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("", member.MasterFlag);
        Assert.Equal("", member.Comment);
    }

    [Theory]
    [InlineData("GLA")]
    [InlineData("FC")]
    [InlineData("GIP")]
    [InlineData("TIP")]
    [InlineData("SP")]
    public void CheckerReportsTheSameProductSheetCategoryFindingsAsMembers(string family)
    {
        var products = CtrExportTestData.CreateProducts();
        var state = new AppState(products);
        state.AddCategory();
        state.Scheme = state.Scheme with
        {
            Details = state.Scheme.Details with { CalculationDate = new DateOnly(2026, 3, 1) }
        };
        var sheet = $"{MemberData.MasterSheet} - {family}";
        var rows = new[]
        {
            new MemberRow { Name = "Blank category" },
            new MemberRow { Name = "Valid category", CategoryFlag = 1000 },
            new MemberRow { Name = "Removed category", CategoryFlag = 1001 }
        };
        state.ActiveQuote.Members.SetSheetRows(sheet, rows);
        var validation = new MemberCensusValidation(state, ChoiceReferenceFixture.MasterData());
        var issue = Assert.Single(validation.Validate(sheet), item => item.Field == "category_flag");
        Assert.Equal(2, issue.Index);

        var findings = FindingRows(state, products);
        var row = Assert.Single(findings, item => item.Length == 5
            && item[1] == sheet && item[2] == issue.Field);
        Assert.Equal(issue.Severity.ToString(), row[0]);
        Assert.Equal("2", row[3]);
        Assert.Equal(issue.Message, row[4]);

        rows[2].CategoryFlag = 1000;
        Assert.DoesNotContain(validation.Validate(sheet), item => item.Field == "category_flag");
        Assert.DoesNotContain(FindingRows(state, products),
            item => item.Length == 5 && item[1] == sheet && item[2] == "category_flag");
    }

    [Fact]
    public async Task EquivalentPackagesAreByteIdenticalAcrossZipTimestampBoundaries()
    {
        var products = CtrExportTestData.CreateProducts();
        var state = new AppState(products);
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet,
            [new MemberRow { Name = "Synthetic" }]);
        var builder = Builder(products);
        var first = builder.Current(state);
        await Task.Delay(TimeSpan.FromSeconds(3));
        var second = builder.Current(state);

        Assert.Equal(first.FileName, second.FileName);
        Assert.Equal(first.Content, second.Content);
        using var firstZip = new ZipArchive(new MemoryStream(first.Content), ZipArchiveMode.Read);
        using var secondZip = new ZipArchive(new MemoryStream(second.Content), ZipArchiveMode.Read);
        Assert.Equal(firstZip.Entries.Select(entry => entry.FullName),
            secondZip.Entries.Select(entry => entry.FullName));
        foreach (var entry in firstZip.Entries)
            Assert.Equal(EntryBytes(entry), EntryBytes(secondZip.GetEntry(entry.FullName)!));
        using var workbook = new ZipArchive(
            new MemoryStream(EntryBytes(firstZip.GetEntry("Checker Review.xlsx")!)), ZipArchiveMode.Read);
        Assert.NotNull(workbook.GetEntry("xl/workbook.xml"));
    }

    [Fact]
    public async Task DirectEditsAssignmentsAndDeletionSurviveRecoveryWithRedaction()
    {
        var products = CtrExportTestData.CreateProducts();
        var state = new AppState(products);
        var editor = new MemberSheetEditor(state);
        editor.AddRow(MemberData.MasterSheet);
        var columns = editor.Columns(MemberData.MasterSheet).ToList();
        int Column(string field) => columns.FindIndex(item => item.Field == field);
        editor.Edit(MemberData.MasterSheet, 0, Column("name"), "Synthetic");
        const string id = "TEST-ID-NOT-A-PERSON";
        editor.Edit(MemberData.MasterSheet, 0, Column("member_id"), id);
        editor.Edit(MemberData.MasterSheet, 0, Column("gla_cat"), "1000");
        var count = MemberLineage.ChangeEvents(state.ActiveQuote.Members.Lineage!).Count;
        editor.Edit(MemberData.MasterSheet, 0, Column("gla_cat"), "1000");
        Assert.Equal(count, MemberLineage.ChangeEvents(state.ActiveQuote.Members.Lineage!).Count);
        editor.RemoveRow(MemberData.MasterSheet, 0);

        var persistence = new StatePersistence(products);
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        var report = ReviewSheet(restored, products, 2);
        Assert.Contains("manual edit", report.Replace('_', ' '));
        Assert.Contains("gla cat", report);
        Assert.Contains("row removed", report);
        Assert.Contains("explicit_row_delete", report);
        Assert.Contains("[redacted ID]", report);
        Assert.DoesNotContain(id, report);
        Assert.Equal(report, ReviewSheet(restored, products, 2));
    }

    [Fact]
    public async Task ReplacementCountsRemainVisibleAfterReload()
    {
        var products = CtrExportTestData.CreateProducts();
        var state = new AppState(products);
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [new MemberRow { Name = "Existing" }]);
        var imported = new MasterCensusImporter(state).Import(
            Encoding.UTF8.GetBytes("Member Name\nNew\n"), "synthetic.csv", true);
        Assert.True(imported.Imported);
        var persistence = new StatePersistence(products);
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        var report = ReviewSheet(restored, products, 2);
        Assert.Contains("sheet imported", report);
        Assert.Contains("replaced row count: 1", report);
        Assert.Contains("imported row count: 1", report);
    }

    private static string ReviewSheet(AppState state, ProductRegistry products, int index)
    {
        var file = Builder(products).Current(state);
        using var archive = new ZipArchive(new MemoryStream(file.Content), ZipArchiveMode.Read);
        return ReadSheet(archive, index);
    }

    private static string[][] FindingRows(AppState state, ProductRegistry products)
    {
        var document = XDocument.Parse(ReviewSheet(state, products, 3));
        XNamespace main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        return document.Descendants(main + "row")
            .Select(row => row.Elements(main + "c")
                .Select(cell => cell.Element(main + "is")?.Element(main + "t")?.Value ?? "").ToArray())
            .ToArray();
    }

    private static string ReviewWorkbookText(AppState state, ProductRegistry products)
    {
        var file = Builder(products).Current(state);
        using var package = new ZipArchive(new MemoryStream(file.Content), ZipArchiveMode.Read);
        using var workbook = new ZipArchive(
            new MemoryStream(EntryBytes(package.GetEntry("Checker Review.xlsx")!)), ZipArchiveMode.Read);
        return string.Join("\n", workbook.Entries.Select(entry => Encoding.UTF8.GetString(EntryBytes(entry))));
    }

    private static byte[] EntryBytes(ZipArchiveEntry entry)
    {
        using var source = entry.Open();
        using var destination = new MemoryStream();
        source.CopyTo(destination);
        return destination.ToArray();
    }

    private static string ReadSheet(ZipArchive package, int index)
    {
        using var input = package.GetEntry("Checker Review.xlsx")!.Open();
        using var bytes = new MemoryStream();
        input.CopyTo(bytes);
        bytes.Position = 0;
        using var workbook = new ZipArchive(bytes, ZipArchiveMode.Read);
        using var sheet = workbook.GetEntry($"xl/worksheets/sheet{index}.xml")!.Open();
        return XDocument.Load(sheet).ToString(SaveOptions.DisableFormatting);
    }

    private static string ReadCtrSheet(ZipArchive package)
    {
        using var input = package.Entries.Single(entry => entry.Name.EndsWith(".ctr", StringComparison.Ordinal)).Open();
        using var bytes = new MemoryStream();
        input.CopyTo(bytes);
        bytes.Position = 0;
        using var ctr = new ZipArchive(bytes, ZipArchiveMode.Read);
        using var sheet = ctr.GetEntry("xl/worksheets/sheet2.xml")!.Open();
        return XDocument.Load(sheet).ToString(SaveOptions.DisableFormatting);
    }

    private static CheckerPackageBuilder Builder(ProductRegistry products) =>
        new(products, ChoiceReferenceFixture.MasterData(), new OrbMasterData(new EmptyOrb()));

    private sealed class EmptyOrb : IOrbMasterReferenceData
    {
        public IReadOnlyList<OrbFieldInfo> GetFields() => [];
        public IReadOnlyList<OrbOptionGroup> GetOptionGroups() => [];
    }
}
