#nullable enable

using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace TenderTool.Application.Import;

public static class CtrSchemeDetailsLayout
{
    public static IReadOnlyDictionary<int, string> Row2 { get; } =
        new ReadOnlyDictionary<int, string>(new Dictionary<int, string>
        {
            [1] = "Quote Type", [2] = "Quote Group", [3] = "Quote Number",
            [4] = "Doer", [5] = "Checker", [6] = "Scheme Name",
            [7] = "Scheme Code -GLA", [8] = "Scheme Code -LSDB",
            [9] = "Scheme Code -CI", [10] = "Scheme Code -Spouse - GLA",
            [11] = "Scheme Code -Spouse - LSDB",
            [12] = "Scheme Code -Terminal Illness Cover",
            [13] = "Scheme Code -Accidental Death",
            [14] = "Scheme Code -Accidental Disability",
            [15] = "Scheme Code -Dismemberment",
            [16] = "Scheme Code -Spouses & Childrens Income Cover",
            [17] = "Scheme Code -Educate a Child", [18] = "Scheme Code -FC",
            [19] = "Scheme Code -Extended Family Cover", [20] = "Scheme Code -GIP",
            [21] = "Scheme Code -TIP", [22] = "Scheme Code -LS", [23] = "Scheme Code -PH",
            [24] = "Effective date of Data", [25] = "Calculation Date",
            [26] = "Commencement Date", [27] = "Intermediary", [28] = "Broker Name",
            [29] = "Client Manager", [30] = "Branch", [31] = "Alexander Forbes Scheme",
            [32] = "Country Scale", [33] = "% Comm Applied", [34] = "Initial Commission",
            [35] = "Collection Commission", [36] = "Collection Fee % of API",
            [37] = "Include VAT on Commission", [38] = "Namibian Stamp Duty",
            [39] = "Premium Frequency", [40] = "Fee Structure",
            [41] = "Annual Rand fee per scheme - GLA", [42] = "Admin fee % of API - GLA",
            [43] = "Annual Rand fee per scheme - GIP", [44] = "Admin fee % of API - GIP",
            [45] = "Annual Rand fee per scheme - FC", [46] = "Admin fee % of API - FC",
            [47] = "Annual Rand fee per scheme - TIP", [48] = "Admin fee % of API - TIP",
            [49] = "Primary", [50] = "Secondary", [51] = "Region", [52] = "Nationwide",
            [53] = "Gauteng", [54] = "Western Cape", [55] = "Kwazulu/Natal",
            [56] = "Mpumalanga", [57] = "North West", [58] = "Limpopo",
            [59] = "OFS", [60] = "Eastern Cape", [61] = "Northern Cape",
            [62] = "Namibia", [63] = "Salary Definition", [65] = "PEAR/TGP %",
            [66] = "GLA", [67] = "LSDB", [68] = "CI", [69] = "Spouse - GLA",
            [70] = "Spouse - LSDB", [71] = "Terminal Illness Cover",
            [72] = "Accidental Death", [73] = "Accidental Disability",
            [74] = "Dismemberment", [75] = "Spouses & Childrens Income Cover",
            [76] = "Educate a Child", [77] = "FC", [78] = "Extended Family Cover",
            [79] = "GIP", [80] = "TIP", [81] = "GLA", [82] = "LSDB", [83] = "CI",
            [84] = "Spouses - GLA", [85] = "Spouses - LSDB",
            [86] = "Terminal Illness Cover", [87] = "Accidental Death",
            [88] = "Accidental Disability", [89] = "Dismemberment",
            [90] = "Spouses & Childrens Income Cover", [91] = "Educate a Child",
            [92] = "FC", [93] = "Extended Family Cover", [94] = "GIP", [95] = "TIP",
            [96] = "GLA", [97] = "LSDB", [98] = "CI", [99] = "Spouses - GLA",
            [100] = "Spouses - LSDB", [101] = "Terminal Illness Cover",
            [102] = "Accidental Death", [103] = "Accidental Disability",
            [104] = "Dismemberment", [105] = "Spouses & Childrens Income Cover",
            [106] = "Educate a Child", [107] = "FC", [108] = "Extended Family Cover",
            [109] = "GIP", [110] = "TIP", [111] = "eSwatini"
        });

    public static IReadOnlyDictionary<int, CtrCellValue> Defaults { get; } =
        new ReadOnlyDictionary<int, CtrCellValue>(new Dictionary<int, CtrCellValue>
        {
            [22] = CtrCellValue.Integer(0), [23] = CtrCellValue.Integer(0),
            [42] = CtrCellValue.Integer(0), [43] = CtrCellValue.Integer(0),
            [44] = CtrCellValue.Integer(0), [45] = CtrCellValue.Integer(0),
            [46] = CtrCellValue.Integer(0), [47] = CtrCellValue.Integer(0),
            [48] = CtrCellValue.Integer(0),
            [81] = CtrCellValue.Integer(1), [82] = CtrCellValue.Integer(1),
            [83] = CtrCellValue.Integer(1), [84] = CtrCellValue.Integer(1),
            [85] = CtrCellValue.Integer(1), [86] = CtrCellValue.Integer(1),
            [87] = CtrCellValue.Integer(1), [88] = CtrCellValue.Integer(1),
            [89] = CtrCellValue.Integer(1), [90] = CtrCellValue.Integer(1),
            [91] = CtrCellValue.Integer(1), [92] = CtrCellValue.Integer(1),
            [93] = CtrCellValue.Integer(1), [94] = CtrCellValue.Integer(1),
            [95] = CtrCellValue.Integer(1),
            [96] = CtrCellValue.Number(0.06), [97] = CtrCellValue.Number(0.075),
            [98] = CtrCellValue.Number(0.075), [99] = CtrCellValue.Number(0.06),
            [100] = CtrCellValue.Number(0.075), [101] = CtrCellValue.Number(0.075),
            [102] = CtrCellValue.Number(0.06), [103] = CtrCellValue.Number(0.075),
            [104] = CtrCellValue.Number(0.075), [105] = CtrCellValue.Number(0.075),
            [106] = CtrCellValue.Number(0.075), [107] = CtrCellValue.Integer(0),
            [108] = CtrCellValue.Number(0.1), [109] = CtrCellValue.Number(0.065),
            [110] = CtrCellValue.Number(0.1)
        });
}
