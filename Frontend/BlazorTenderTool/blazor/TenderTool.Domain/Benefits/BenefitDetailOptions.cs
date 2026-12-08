#nullable enable

using System.Globalization;
using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Benefits;

public sealed class BenefitDetailOptions
{
    public BenefitDetailOptions(CategoryMasterData masterData)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        DisabilityTypes = masterData.Options("DISABILITY_TYPES").AsReadOnly();
        ExtendedDisabilityTypes = masterData.Options("EXTENDED_DISABILITY_TYPES").AsReadOnly();
        InitialPeriods = masterData.Options("INITIAL_PERIODS").AsReadOnly();
        YesNo = masterData.Options("YES_NO").AsReadOnly();
        WaiverPctSpecified = masterData.Options("WAIVER_PCT_SPECIFIED").AsReadOnly();
        PaymentTypes = masterData.Options("PAYMENT_TYPES").AsReadOnly();
        EscalationTypes = masterData.Options("ESCALATION_TYPES_HCC").AsReadOnly();
        HccPaymentPeriods = Array.AsReadOnly(masterData.Options("HCC_PAYMENT_PERIODS")
            .Select(value => int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture))
            .ToArray());
    }

    public IReadOnlyList<string> DisabilityTypes { get; }
    public IReadOnlyList<string> ExtendedDisabilityTypes { get; }
    public IReadOnlyList<string> InitialPeriods { get; }
    public IReadOnlyList<string> YesNo { get; }
    public IReadOnlyList<string> WaiverPctSpecified { get; }
    public IReadOnlyList<string> PaymentTypes { get; }
    public IReadOnlyList<string> EscalationTypes { get; }
    public IReadOnlyList<int> HccPaymentPeriods { get; }
}
