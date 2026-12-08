#nullable enable

using TenderTool.Application.Members;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Calculators;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Tests.Persistence;

namespace TenderTool.Tests.Members;

public sealed class MemberAgeBenefitTests
{
    private const string Sheet = "Member Data - GLA";
    private static readonly DateOnly Date = new(2026, 4, 1);

    [Fact]
    public void BandsClearSkippedCellsAndLeaveOtherCategoriesAndFieldsAlone()
    {
        var state = State();
        var rows = new[]
        {
            Row("15/06/1980", 100000, 1000), Row("15/06/2010", 50000, 1000),
            Row("bad", 100000, 1000), Row("15/06/1980", null, 1000),
            Row("15/06/1980", 100000, 1001)
        };
        foreach (var row in rows) { row.Computed["GLA"] = 77; row.Computed["CI"] = 55; }
        state.ActiveQuote.Members.SetSheetRows(Sheet, rows);
        var service = new MemberAgeBenefit(state, TimeProvider.System);
        var result = service.Calculate(Request() with
        {
            Bands = [new AgeBand(0, 40, AgeBenefit.BandFlat, 100000),
                     new AgeBand(41, 99, AgeBenefit.BandMultiple, 3, 250000)]
        });

        Assert.Equal((4, 2, 2), (result.Matched.Count, result.Calculated, result.Skipped));
        Assert.Equal(250000, rows[0].Computed["GLA"]!.GetValue<double>());
        Assert.Equal(100000, rows[1].Computed["GLA"]!.GetValue<double>());
        Assert.Null(rows[2].Computed["GLA"]);
        Assert.Null(rows[3].Computed["GLA"]);
        Assert.Equal(77, rows[4].Computed["GLA"]!.GetValue<int>());
        Assert.All(rows, row => Assert.Equal(55, row.Computed["CI"]!.GetValue<int>()));
        Assert.Equal(("15/06/1980", 100000, 1000), (rows[0].Dob, rows[0].Salary, rows[0].CategoryFlag));
        Assert.Null(state.ActiveQuote.Members.Lineage);
    }

    [Fact]
    public void FormulaUsesChosenDateAndNextBirthdayAndOnlyActiveQuote()
    {
        var state = State();
        var first = state.ActiveQuote;
        var firstRow = Row("29/02/2000", null, 1000);
        first.Members.SetSheetRows(Sheet, [firstRow]);
        state.AddQuote();
        var secondRow = Row("29/02/2000", null, 1000);
        state.ActiveQuote.Members.SetSheetRows(Sheet, [secondRow]);
        var service = new MemberAgeBenefit(state, TimeProvider.System);

        var result = service.Calculate(Request() with
        {
            CalculationDate = new DateOnly(2026, 2, 28), NextBirthday = true,
            Formula = "age*100", FormulaCap = 2600
        });

        Assert.Equal(1, result.Calculated);
        Assert.Equal(2600, secondRow.Computed["GLA"]!.GetValue<double>());
        Assert.Empty(firstRow.Computed);
    }

    [Fact]
    public void InvalidRequestsDoNotChangeComputedValues()
    {
        var state = State();
        var row = Row("15/06/1980", 100000, 1000);
        row.Computed["GLA"] = 77;
        state.ActiveQuote.Members.SetSheetRows(Sheet, [row]);
        var service = new MemberAgeBenefit(state, TimeProvider.System);
        var overlapping = Request() with { Bands = [new AgeBand(0, 40), new AgeBand(40, 60)] };

        Assert.Equal("The age bands overlap.",
            Assert.Throws<InvalidOperationException>(() => service.Calculate(overlapping)).Message);
        Assert.Throws<FormulaError>(() => service.Calculate(Request() with { Formula = "1/0" }));
        Assert.Throws<InvalidOperationException>(() => service.Calculate(Request() with { Output = "invalid" }));
        Assert.Throws<InvalidOperationException>(() => service.Calculate(Request() with { Category = 1001 }));
        Assert.Throws<InvalidOperationException>(() => service.Calculate(Request() with { Sheet = MemberData.MasterSheet }));
        Assert.Equal(77, row.Computed["GLA"]!.GetValue<int>());
    }

    [Fact]
    public void OnlyCalculatedColumnsAreOffered()
    {
        var service = new MemberAgeBenefit(State(), TimeProvider.System);
        Assert.Empty(service.Outputs(MemberData.MasterSheet));
        Assert.Contains("GLA", service.Outputs(Sheet));
        Assert.Contains("Spouse's Life Cover", service.Outputs("Member Data - SP"));
        Assert.Empty(service.Outputs("Member Data - FC"));
    }

    [Fact]
    public async Task CalculatedScratchValuesAreTransientAcrossSqliteRecovery()
    {
        var state = State();
        var row = Row("15/06/1980", 100000, 1000);
        state.ActiveQuote.Members.SetSheetRows(Sheet, [row]);
        new MemberAgeBenefit(state, TimeProvider.System).Calculate(Request() with { Formula = "salary*3" });
        Assert.Equal(300000, row.Computed["GLA"]!.GetValue<double>());
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var restored = new AppState();
        var recovery = new LocalAutosaveSession(restored, repository);
        await recovery.RecoverAsync(saved);
        var recovered = Assert.Single(restored.ActiveQuote.Members.GetSheetRows(Sheet));
        Assert.Empty(recovered.Computed);
        Assert.Equal(("15/06/1980", 100000, 1000), (recovered.Dob, recovered.Salary, recovered.CategoryFlag));
        await recovery.ReleaseAsync();
    }

    private static AppState State()
    {
        var state = new AppState();
        state.AddCategory("Synthetic");
        return state;
    }

    private static MemberRow Row(string dob, double? salary, int category) =>
        new() { Name = "Synthetic", Dob = dob, Salary = salary, CategoryFlag = category };

    private static MemberAgeBenefitRequest Request() => new()
    {
        Sheet = Sheet, Category = 1000, Output = "GLA", CalculationDate = Date
    };
}
