#nullable enable

using System.Globalization;
using Microsoft.AspNetCore.Components;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;
using TenderTool.Web.Validation;

namespace TenderTool.Web.Components.Pages;

public partial class PremiumRefundEditor
{
    [Inject] private CategoryMasterData MasterData { get; set; } = default!;

    [Parameter, EditorRequired]
    public PremiumRefund PremiumRefund { get; set; } = new();

    [Parameter]
    public bool Disabled { get; set; }

    [Parameter]
    public EventCallback<PremiumRefund> OnChanged { get; set; }

    private IReadOnlyList<string> _periodOptions = [];
    private IReadOnlyList<string> _premiumDefinitionOptions = [];
    private IReadOnlyList<string> _sharePctOptions = [];
    private IReadOnlyList<string> _pctOfPremiumOptions = [];
    private IReadOnlyList<string> _lossesCarriedForwardOptions = [];
    private IReadOnlyList<string> ProProducts => PremiumRefundOptions.ProProducts;
    private Dictionary<string, bool> _applies = new(StringComparer.Ordinal);
    private bool _enabled;
    private string _period = string.Empty;
    private string _premiumDefinition = string.Empty;
    private string _sharePct = string.Empty;
    private string _pctOfPremium = string.Empty;
    private string _lossesCarriedForward = string.Empty;
    private decimal _loadingPercent;
    private IReadOnlyList<ValidationIssue> _issues = [];
    private string LoadingText => _loadingPercent.ToString("F2", CultureInfo.InvariantCulture);

    protected override void OnInitialized()
    {
        _periodOptions = MasterData.ProOptions("period");
        _premiumDefinitionOptions = MasterData.ProOptions("premium_definition");
        _sharePctOptions = MasterData.ProOptions("share_pct");
        _pctOfPremiumOptions = MasterData.ProOptions("pct_of_premium");
        _lossesCarriedForwardOptions = MasterData.Options("YES_NO");
        if (_lossesCarriedForwardOptions.Count == 0)
        {
            throw new InvalidOperationException(
                "The YES_NO reference group contains no Premium Refund options.");
        }
    }

    protected override void OnParametersSet()
    {
        _enabled = PremiumRefund.Enabled;
        _period = PremiumRefund.Period is null
            ? string.Empty
            : SelectOption(
                _periodOptions,
                PremiumRefund.Period.Value.ToString(CultureInfo.InvariantCulture));
        _premiumDefinition = SelectOption(_premiumDefinitionOptions, PremiumRefund.PremiumDefinition);
        _sharePct = NearestPercentageOption(_sharePctOptions, PremiumRefund.SharePct);
        _pctOfPremium = NearestPercentageOption(_pctOfPremiumOptions, PremiumRefund.PctOfPremium);
        _lossesCarriedForward = SelectOption(
            _lossesCarriedForwardOptions,
            PremiumRefund.LossesCarriedForward);
        _loadingPercent = DisplayLoading(PremiumRefund.ProLoading);
        _applies = new Dictionary<string, bool>(PremiumRefund.Applies, StringComparer.Ordinal);
        _issues = PremiumRefund.Enabled
            ? ProductRules.CheckPro(PremiumRefund, MasterData)
                .Select(PresentIssue)
                .ToArray()
            : [];
    }

    private static ValidationTarget Target(string field) => new("premium-refund", field);

    private static ValidationIssue PresentIssue(Issue issue)
    {
        var presented = LegacyValidationAdapter.FromIssue(issue);
        return issue.Field is "period" or "premium_definition" or "share_pct" or "pct_of_premium"
            or "losses_carried_forward" or "pro_loading"
            ? LegacyValidationAdapter.Field(presented, Target(issue.Field)) : presented;
    }

    private IReadOnlyList<ValidationIssue> IssuesFor(string field) =>
        _issues.Where(issue => issue.Targets.Contains(Target(field))).ToArray();

    private Task ChangeEnabledAsync(ChangeEventArgs args)
    {
        _enabled = args.Value is true;
        return NotifyChangedAsync();
    }

    private Task ChangePeriodAsync(ChangeEventArgs args)
    {
        var selected = args.Value?.ToString() ?? string.Empty;
        _period = selected.Length == 0 ? string.Empty : SelectOption(_periodOptions, selected);
        return NotifyChangedAsync();
    }

    private Task ChangePremiumDefinitionAsync(ChangeEventArgs args)
    {
        _premiumDefinition = SelectOption(_premiumDefinitionOptions, args.Value?.ToString());
        return NotifyChangedAsync();
    }

    private Task ChangeSharePctAsync(ChangeEventArgs args)
    {
        _sharePct = SelectOption(PercentageOptions(_sharePctOptions), args.Value?.ToString());
        return NotifyChangedAsync();
    }

    private Task ChangePctOfPremiumAsync(ChangeEventArgs args)
    {
        _pctOfPremium = SelectOption(PercentageOptions(_pctOfPremiumOptions), args.Value?.ToString());
        return NotifyChangedAsync();
    }

    private Task ChangeLossesCarriedForwardAsync(ChangeEventArgs args)
    {
        _lossesCarriedForward = SelectOption(
            _lossesCarriedForwardOptions,
            args.Value?.ToString());
        return NotifyChangedAsync(lossesChanged: true);
    }

    private Task ChangeLoadingAsync(ChangeEventArgs args)
    {
        if (!decimal.TryParse(
                args.Value?.ToString(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var value))
        {
            return Task.CompletedTask;
        }

        _loadingPercent = Math.Round(
            Math.Clamp(value, 0m, 100m),
            2,
            MidpointRounding.AwayFromZero);
        return NotifyChangedAsync();
    }

    private Task ChangeApplicabilityAsync(string code, ChangeEventArgs args)
    {
        _applies[code] = args.Value is true;
        return NotifyChangedAsync();
    }

    private Task NotifyChangedAsync(bool lossesChanged = false)
    {
        var applies = new Dictionary<string, bool>(PremiumRefund.Applies, StringComparer.Ordinal);
        foreach (var code in ProProducts)
        {
            applies[code] = IsApplicable(code);
        }

        var updated = PremiumRefund with
        {
            Enabled = _enabled,
            Period = ParsePeriod(_period),
            PremiumDefinition = _premiumDefinition,
            SharePct = ParsePercentage(_sharePct),
            PctOfPremium = ParsePercentage(_pctOfPremium),
            LossesCarriedForward = lossesChanged
                ? _lossesCarriedForward
                : PremiumRefund.LossesCarriedForward,
            ProLoading = _loadingPercent / 100m,
            Applies = applies
        };
        return OnChanged.InvokeAsync(updated);
    }

    private bool IsApplicable(string code) =>
        _applies.TryGetValue(code, out var applies) && applies;

    private static IReadOnlyList<string> PercentageOptions(IReadOnlyList<string> options) =>
        options.Select(option => $"{option}%").ToArray();

    private static string SelectOption(IReadOnlyList<string> options, string? selected) =>
        options.FirstOrDefault(option =>
            string.Equals(option, selected, StringComparison.Ordinal))
        ?? string.Empty;

    private static string NearestPercentageOption(
        IReadOnlyList<string> options,
        decimal? fraction)
    {
        var displayOptions = PercentageOptions(options);
        if (fraction is null || displayOptions.Count == 0)
        {
            return displayOptions.FirstOrDefault() ?? string.Empty;
        }

        var target = fraction.Value * 100m;
        var bestIndex = 0;
        decimal? bestDistance = null;
        for (var index = 0; index < displayOptions.Count; index++)
        {
            if (!TryParsePercentage(displayOptions[index], out var value))
            {
                continue;
            }

            var distance = Math.Abs(value - target);
            if (bestDistance is null || distance < bestDistance)
            {
                bestDistance = distance;
                bestIndex = index;
            }
        }

        return displayOptions[bestIndex];
    }

    private static decimal DisplayLoading(decimal? fraction) =>
        Math.Round(
            Math.Clamp(fraction.GetValueOrDefault() * 100m, 0m, 100m),
            2,
            MidpointRounding.AwayFromZero);

    private static int? ParsePeriod(string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var period)
            ? period
            : null;

    private static decimal ParsePercentage(string value) =>
        TryParsePercentage(value, out var percentage)
            ? percentage / 100m
            : 0m;

    private static bool TryParsePercentage(string value, out decimal percentage) =>
        decimal.TryParse(
            value.TrimEnd('%'),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out percentage);
}
