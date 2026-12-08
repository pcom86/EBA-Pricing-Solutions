#nullable enable

using Microsoft.AspNetCore.Components;
using TenderTool.Application.Members;
using TenderTool.Domain.Calculators;
using TenderTool.Domain.Core;

namespace TenderTool.Web.Components.Members;

public partial class AgeBenefitPanel
{
    [Inject] private MemberAgeBenefit Calculator { get; set; } = default!;
    [Parameter, EditorRequired] public string Sheet { get; set; } = string.Empty;
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public EventCallback<MemberAgeBenefitRequest> OnCalculate { get; set; }
    [Parameter] public EventCallback OnCancel { get; set; }

    private readonly List<AgeBand> _bands = [];
    private int _category;
    private string _output = string.Empty;
    private DateOnly _date;
    private bool _nextBirthday;
    private bool _formulaMode;
    private int _minAge;
    private int _maxAge = 120;
    private bool _multiple;
    private string _value = string.Empty;
    private string _bandCap = string.Empty;
    private string _formula = string.Empty;
    private string _formulaCap = string.Empty;
    private int _previewAge = 35;
    private string _previewSalary = "250000";
    private string? _preview;
    private string? _error;

    protected override void OnInitialized()
    {
        _category = Calculator.Categories.FirstOrDefault()?.Id.Value ?? 0;
        _output = Calculator.Outputs(Sheet).FirstOrDefault() ?? string.Empty;
        _date = Calculator.DefaultDate;
    }

    private void AddBand()
    {
        _error = null;
        if (_minAge is < 0 or > 120 || _maxAge is < 0 or > 120)
        {
            _error = "Ages must be between 0 and 120.";
            return;
        }
        if (!TryNumber(_value, false, out var value) || !TryNumber(_bandCap, true, out var cap))
        {
            _error = "Enter a numeric value and a numeric or blank max cover.";
            return;
        }
        var band = new AgeBand(_minAge, _maxAge,
            _multiple ? AgeBenefit.BandMultiple : AgeBenefit.BandFlat, value!.Value, cap);
        var problem = AgeBenefit.ValidateBands([.. _bands, band]);
        if (problem is not null) _error = problem;
        else _bands.Add(band);
    }

    private void RemoveBand(AgeBand band) => _bands.Remove(band);
    private void ClearBands() => _bands.Clear();

    private void PreviewFormula()
    {
        _error = null;
        if (_previewAge is < 0 or > 120 || !TryNumber(_previewSalary, false, out var salary)
            || !TryNumber(_formulaCap, true, out var cap))
        {
            _error = "Enter a valid age, salary and numeric or blank max cover.";
            return;
        }
        try { _preview = $"Result: {Calculator.PreviewFormula(_formula, _previewAge, salary!.Value, cap):N2}"; }
        catch (FormulaError exception) { _preview = exception.Message; }
    }

    private Task CalculateAsync()
    {
        _error = null;
        if (!TryNumber(_formulaMode ? _formulaCap : string.Empty, true, out var cap))
        {
            _error = "Max cover must be numeric or left blank.";
            return Task.CompletedTask;
        }
        return OnCalculate.InvokeAsync(new MemberAgeBenefitRequest
        {
            Sheet = Sheet, Category = _category, Output = _output, CalculationDate = _date,
            NextBirthday = _nextBirthday, Bands = _formulaMode ? null : _bands.ToArray(),
            Formula = _formula, FormulaCap = cap
        });
    }

    private static bool TryNumber(string text, bool optional, out double? value)
    {
        value = Coerce.AsNum(text, asInt: false) as double?;
        return string.IsNullOrWhiteSpace(text) && optional
            || value is double number && double.IsFinite(number);
    }
}
