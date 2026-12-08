#nullable enable

using System.Collections.Generic;

namespace TenderTool.Domain.Orb;

public sealed record OrbOptionGroup(string Key, IReadOnlyList<string> Values);
