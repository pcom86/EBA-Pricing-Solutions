#nullable enable

using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace TenderTool.Application.Import;

public static class CtrBenefitDetailMaps
{
    public static IReadOnlyDictionary<int, string> Gip { get; } =
        new ReadOnlyDictionary<int, string>(new Dictionary<int, string> // standards-allow: HARDCODED_LIST -- fixed CatInput GIP detail-column mapping from the CTR template
        {
            [167] = "initial.disability_type",
            [168] = "initial.initial_period",
            [169] = "initial.layers[0].pct",
            [170] = "initial.layers[0].threshold",
            [171] = "initial.layers[1].pct",
            [172] = "initial.layers[1].threshold",
            [173] = "initial.layers[2].pct",
            [174] = "initial.layers[2].threshold",
            [175] = "initial.layers[3].pct",
            [176] = "initial.layers[3].threshold",
            [177] = "initial.plus_additional_pct",
            [178] = "initial.plus_additional_threshold",
            [179] = "initial.overall_maximum",
            [180] = "employer_waiver",
            [181] = "employee_waiver",
            [182] = "extended.disability_type",
            [183] = "extended.layers[0].pct",
            [184] = "extended.layers[0].threshold",
            [185] = "extended.layers[1].pct",
            [186] = "extended.layers[1].threshold",
            [187] = "extended.layers[2].pct",
            [188] = "extended.layers[2].threshold",
            [189] = "extended.layers[3].pct",
            [190] = "extended.layers[3].threshold",
            [191] = "extended.overall_maximum",
            [192] = "hcc.include",
            [193] = "hcc.payment_period_months",
            [194] = "hcc.payment_type",
            [195] = "hcc.nominal_amount",
            [196] = "hcc.escalation_type",
            [197] = "hcc.escalation_pct",
            [240] = "waiver_pct_specified"
        });

    public static IReadOnlyDictionary<int, string> Tip { get; } =
        new ReadOnlyDictionary<int, string>(new Dictionary<int, string> // standards-allow: HARDCODED_LIST -- fixed CatInput TIP detail-column mapping from the CTR template
        {
            [209] = "initial.disability_type",
            [210] = "initial.initial_period",
            [211] = "initial.layers[0].pct",
            [212] = "initial.layers[0].threshold",
            [213] = "initial.layers[1].pct",
            [214] = "initial.layers[1].threshold",
            [215] = "initial.layers[2].pct",
            [216] = "initial.layers[2].threshold",
            [217] = "initial.layers[3].pct",
            [218] = "initial.layers[3].threshold",
            [219] = "initial.plus_additional_pct",
            [220] = "initial.plus_additional_threshold",
            [221] = "initial.overall_maximum",
            [222] = "employer_waiver",
            [223] = "employee_waiver",
            [224] = "extended.disability_type",
            [225] = "extended.layers[0].pct",
            [226] = "extended.layers[0].threshold",
            [227] = "extended.layers[1].pct",
            [228] = "extended.layers[1].threshold",
            [229] = "extended.layers[2].pct",
            [230] = "extended.layers[2].threshold",
            [231] = "extended.layers[3].pct",
            [232] = "extended.layers[3].threshold",
            [233] = "extended.overall_maximum",
            [234] = "hcc.include",
            [235] = "hcc.payment_period_months",
            [236] = "hcc.payment_type",
            [237] = "hcc.nominal_amount",
            [238] = "hcc.escalation_type",
            [239] = "hcc.escalation_pct",
            [242] = "waiver_pct_specified"
        });

    public static IReadOnlyDictionary<int, string> ExtendedFamily { get; } =
        new ReadOnlyDictionary<int, string>(new Dictionary<int, string> // standards-allow: HARDCODED_LIST -- fixed CatInput Extended Family detail-column mapping from the CTR template
        {
            [245] = "ext_other_fam_selected",
            [246] = "ext_parents_selected",
            [247] = "proportion_males",
            [248] = "average_annual_salary",
            [249] = "extended_parent_dist_available",
            [250] = "extended_family_dist_available",
            [251] = "@parent_bands",
            [252] = "@family_bands"
        });

    public static IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>> ByProduct { get; } =
        new ReadOnlyDictionary<string, IReadOnlyDictionary<int, string>>(
            new Dictionary<string, IReadOnlyDictionary<int, string>> // standards-allow: HARDCODED_LIST -- fixed product-to-template-map lookup
            {
                ["GIP"] = Gip,
                ["TIP"] = Tip,
                ["Extended Family Cover"] = ExtendedFamily
            });
}
