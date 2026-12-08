#nullable enable

namespace TenderTool.Infrastructure.Schemes.Persistence.Entities;

public sealed class ReferenceDataSettingsEntity
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    public DateOnly EffectiveDataMinimumDate { get; set; } =
        new(2022, 1, 1);

    public DateOnly CalculationMinimumDate { get; set; } =
        new(2022, 1, 1);

    public DateOnly CommencementMinimumDate { get; set; } =
        new(2022, 1, 1);

    public DateTimeOffset ModifiedAt { get; set; }

    public string ModifiedBy { get; set; } =
        string.Empty;

    public string ConcurrencyToken { get; set; } =
        Guid.NewGuid().ToString("N");
}
