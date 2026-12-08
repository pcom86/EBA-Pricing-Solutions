#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace TenderTool.Domain.Orb;

public static class OrbDetails
{
    public static IReadOnlyList<string> ProductColumns { get; } = Array.AsReadOnly( // standards-allow: HARDCODED_LIST -- fixed ORB sheet column layout (structural, not master data)
    [
        "GLA",
        "LSDB_Standalone",
        "CI_Standalone",
        "LSDB_Accelerator",
        "CI_Accelerator"
    ]);

    public static IReadOnlyDictionary<string, OrbColumnSourceProduct> ColumnSourceProducts { get; } =
        new ReadOnlyDictionary<string, OrbColumnSourceProduct>(
            new Dictionary<string, OrbColumnSourceProduct>(StringComparer.Ordinal)
            {
                ["GLA"] = new("GLA", null),
                ["LSDB_Standalone"] = new("LSDB", "standalone"),
                ["CI_Standalone"] = new("CI", "standalone"),
                ["LSDB_Accelerator"] = new("LSDB", "accelerator"),
                ["CI_Accelerator"] = new("CI", "accelerator")
            });

    public const int MaxAgeBands = 20;
}
