#nullable enable

namespace TenderTool.Domain.Categories;

public readonly record struct CategoryId
{
    public const int FirstCode = 1000;
    public const int MaximumCount = 20;

    public CategoryId(int value)
    {
        if (value < FirstCode || value >= FirstCode + MaximumCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                $"Category codes must be between {FirstCode} and "
                + $"{FirstCode + MaximumCount - 1}.");
        }

        Value = value;
    }

    public int Value { get; }
}
