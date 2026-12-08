#nullable enable

using System.Collections.Generic;

namespace TenderTool.Domain.Rules;

public interface IFieldDefaults
{
    IReadOnlyList<FieldDefaultRecord> GetDefaults();
}
