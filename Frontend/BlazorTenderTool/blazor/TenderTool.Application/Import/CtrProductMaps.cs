#nullable enable

using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace TenderTool.Application.Import;

public static class CtrProductMaps
{
    public static IReadOnlyDictionary<string, string?> PresenceToCode { get; } =
        new ReadOnlyDictionary<string, string?>(new Dictionary<string, string?> // standards-allow: HARDCODED_LIST -- fixed CTR template product headers and corresponding application codes
        {
            ["GLA"] = "GLA",
            ["LSDB"] = "LSDB",
            ["CI"] = "CI",
            ["Spouse - GLA"] = "Spouse - GLA",
            ["Spouse - LSDB"] = "Spouse - LSDB",
            ["FC"] = "FC",
            ["GIP"] = "GIP",
            ["TIP"] = "TIP",
            ["Terminal Illness Cover"] = "Terminal Illness Cover",
            ["Accidental Death"] = "Accidental Death",
            ["Accidental Disability"] = "Accidental Disability",
            ["Dismemberment"] = "Dismemberment",
            ["S&C Income Cover"] = "Spouses & Children's Income Cover",
            ["Educate a Child"] = "Education",
            ["Extended Family Cover"] = "Extended Family Cover",
            ["DC Risk"] = null
        });

    public static IReadOnlyDictionary<string, (string Code, string? Variant)> GroupToProduct { get; } =
        new ReadOnlyDictionary<string, (string Code, string? Variant)>(
            new Dictionary<string, (string Code, string? Variant)> // standards-allow: HARDCODED_LIST -- fixed CTR detail-block group headers and product variants
            {
                ["Group Life Assurance"] = ("GLA", null),
                ["LSDB - Accelerator"] = ("LSDB", "accelerator"),
                ["Critical Incidents - Accelerator"] = ("CI", "accelerator"),
                ["Spouses - GLA"] = ("Spouse - GLA", null),
                ["Spouses - LSDB"] = ("Spouse - LSDB", null),
                ["Standalone LSDB"] = ("LSDB", "standalone"),
                ["Standalone CI"] = ("CI", "standalone"),
                ["Terminal Illness Cover"] = ("Terminal Illness Cover", null),
                ["Accidental Death"] = ("Accidental Death", null),
                ["Accidental Disability"] = ("Accidental Disability", null),
                ["Dismemberment"] = ("Dismemberment", null),
                ["S & C Income Cover"] = ("Spouses & Children's Income Cover", null),
                ["Educate a Child"] = ("Education", null),
                ["FC"] = ("FC", null),
                ["GIP"] = ("GIP", null),
                ["TIP"] = ("TIP", null),
                ["Ext FC"] = ("Extended Family Cover", null)
            });
}
