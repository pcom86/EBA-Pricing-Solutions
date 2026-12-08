#nullable enable

namespace TenderTool.Domain.Calculators;

public sealed class FormulaError : Exception
{
    public FormulaError(string message) : base(message)
    {
    }
}
