#nullable enable

using TenderTool.Domain.Calculators;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Members;

public sealed class MemberAgeBenefit(AppState state, TimeProvider clock)
{
    public IReadOnlyList<Category> Categories => state.Categories.Items;

    public DateOnly DefaultDate => state.Scheme.Details.CalculationDate
        ?? DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public IReadOnlyList<string> Outputs(string sheet) =>
        MemberData.ColumnsFor(sheet)
            .Where(column => column.Kind == MemberSheetColumnKind.Calculated)
            .Select(column => column.Header).ToArray();

    public double PreviewFormula(string expression, int age, double salary, double? cap) =>
        AgeBenefit.ApplyCap(AgeBenefit.EvalFormula(expression, age, salary), cap);

    public ComputeResult Calculate(MemberAgeBenefitRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!MemberData.AllSheets.Contains(request.Sheet, StringComparer.Ordinal)
            || !Outputs(request.Sheet).Contains(request.Output, StringComparer.Ordinal))
            throw new InvalidOperationException("Select an available calculated output column.");
        if (!Categories.Any(category => category.Id.Value == request.Category))
            throw new InvalidOperationException("Select an available category.");
        var (calculator, needsSalary) = BuildCalculator(request);
        var rows = state.ActiveQuote.Members.GetSheetRows(request.Sheet);
        var result = AgeBenefit.Compute(
            rows.Select(row => new AgeBenefitMember(row.Dob, row.Salary, row.CategoryFlag)),
            request.Category, request.CalculationDate, request.NextBirthday, calculator, needsSalary);
        foreach (var index in result.Matched) rows[index].Computed.Remove(request.Output);
        foreach (var (index, value) in result.Values) rows[index].Computed[request.Output] = value;
        return result;
    }

    private static (Func<int, double?, double?> Calculator, bool NeedsSalary) BuildCalculator(
        MemberAgeBenefitRequest request)
    {
        if (request.Bands is { } bands)
        {
            var problem = AgeBenefit.ValidateBands(bands);
            if (problem is not null) throw new InvalidOperationException(problem);
            if (bands.Any(band => !double.IsFinite(band.Value)
                || band.Cap is double cap && !double.IsFinite(cap)))
                throw new InvalidOperationException("Band values must be finite.");
            return AgeBenefit.MakeBandCalculator(bands);
        }
        if (request.FormulaCap is double formulaCap && !double.IsFinite(formulaCap))
            throw new InvalidOperationException("Max cover must be finite.");
        AgeBenefit.EvalFormula(request.Formula, 35, 250000);
        return AgeBenefit.MakeFormulaCalculator(request.Formula, request.FormulaCap);
    }
}
