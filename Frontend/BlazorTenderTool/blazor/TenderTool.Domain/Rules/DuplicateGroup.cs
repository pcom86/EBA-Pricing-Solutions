#nullable enable

using System.Collections.Generic;

namespace TenderTool.Domain.Rules;

public sealed record DuplicateGroup(string Kind, IReadOnlyList<int> Rows);
