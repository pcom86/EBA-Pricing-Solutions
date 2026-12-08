#nullable enable

namespace TenderTool.Domain.Rules;

public sealed record CategoryDropdownOption(
    string OptionGroup,
    string Value,
    int SortOrder,
    bool AllowsConversion = true);
