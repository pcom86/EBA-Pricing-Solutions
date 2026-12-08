#nullable enable

using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace TenderTool.Application.Import;

internal static class CtrSchemeDetailsTables
{
    internal static IReadOnlyDictionary<string, string> CodeHeaders { get; } =
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string> // standards-allow: HARDCODED_LIST -- fixed Scheme Details template headers map to product codes
        {
            ["Scheme Code -GLA"] = "GLA",
            ["Scheme Code -LSDB"] = "LSDB",
            ["Scheme Code -CI"] = "CI",
            ["Scheme Code -Spouse - GLA"] = "Spouse - GLA",
            ["Scheme Code -Spouse - LSDB"] = "Spouse - LSDB",
            ["Scheme Code -Terminal Illness Cover"] = "Terminal Illness Cover",
            ["Scheme Code -Accidental Death"] = "Accidental Death",
            ["Scheme Code -Accidental Disability"] = "Accidental Disability",
            ["Scheme Code -Dismemberment"] = "Dismemberment",
            ["Scheme Code -Spouses & Childrens Income Cover"] = "Spouses & Children's Income Cover",
            ["Scheme Code -Educate a Child"] = "Education",
            ["Scheme Code -FC"] = "FC",
            ["Scheme Code -Extended Family Cover"] = "Extended Family Cover",
            ["Scheme Code -GIP"] = "GIP",
            ["Scheme Code -TIP"] = "TIP"
        });

    internal static IReadOnlyDictionary<string, string> PresenceHeaders { get; } =
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string> // standards-allow: HARDCODED_LIST -- fixed Scheme Details product selection headers map to product codes
        {
            ["GLA"] = "GLA",
            ["LSDB"] = "LSDB",
            ["CI"] = "CI",
            ["Spouse - GLA"] = "Spouse - GLA",
            ["Spouse - LSDB"] = "Spouse - LSDB",
            ["Terminal Illness Cover"] = "Terminal Illness Cover",
            ["Accidental Death"] = "Accidental Death",
            ["Accidental Disability"] = "Accidental Disability",
            ["Dismemberment"] = "Dismemberment",
            ["Spouses & Childrens Income Cover"] = "Spouses & Children's Income Cover",
            ["Educate a Child"] = "Education",
            ["FC"] = "FC",
            ["Extended Family Cover"] = "Extended Family Cover",
            ["GIP"] = "GIP",
            ["TIP"] = "TIP"
        });

    internal static IReadOnlyDictionary<int, string> RowOneMarkers { get; } =
        new ReadOnlyDictionary<int, string>(new Dictionary<int, string> // standards-allow: HARDCODED_LIST -- fixed Scheme Details export section labels
        {
            [32] = "Commission Structre",
            [39] = "Fee Structure",
            [49] = "Rating Selections",
            [81] = "Pricing Basis",
            [96] = "Fees Priced",
            [111] = "Add eSwatini"
        });

    internal static IReadOnlyList<string> BasicFeeLabels { get; } =
        Array.AsReadOnly(new[] // standards-allow: HARDCODED_LIST -- fixed Scheme Details basic-fee template row labels
        {
            "GLA",
            "LSDB",
            "CI",
            "Spouse - GLA",
            "Spouse - LSDB",
            "Terminal Illness Cover",
            "Accidental Death",
            "Accidental Disability",
            "Dismemberment",
            "Spouses & Childrens Income Cover",
            "Educate a Child",
            "FC",
            "Extended Family Cover",
            "GIP",
            "TIP"
        });

    internal static IReadOnlySet<int> DateColumns { get; } =
        new HashSet<int> { 24, 25, 26 };

    internal static IReadOnlySet<string> VariantProducts { get; } =
        new HashSet<string>(System.StringComparer.Ordinal) { "LSDB", "CI" };

    internal static IReadOnlyDictionary<string, string> VariantText { get; } =
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string> // standards-allow: HARDCODED_LIST -- fixed CTR variant display labels
        {
            ["accelerator"] = "Accelerator",
            ["standalone"] = "Standalone"
        });
}
