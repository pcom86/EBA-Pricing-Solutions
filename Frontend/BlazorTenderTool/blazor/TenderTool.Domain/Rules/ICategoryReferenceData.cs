#nullable enable

using System.Collections.Generic;

namespace TenderTool.Domain.Rules;

public interface ICategoryReferenceData
{
    IReadOnlyList<CategoryFieldReference> GetFields();
    IReadOnlyList<CategoryDetailFieldReference> GetDetailFields();
    IReadOnlyList<CategoryDropdownOption> GetDropdownOptions();
    IReadOnlyList<CategoryKeyedCap> GetKeyedCaps();
    IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules();
}
