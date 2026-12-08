#nullable enable

namespace TenderTool.Domain.Calculators;

public sealed record AgeBenefitMember(
    object? Dob,
    double? Salary,
    int? CategoryFlag);
