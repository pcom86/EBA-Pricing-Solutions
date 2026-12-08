#nullable enable

using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace TenderTool.Application.Import;

public static class CtrLabelSets
{
    public static IReadOnlyDictionary<string, string> LabelOverride { get; } =
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string> // standards-allow: HARDCODED_LIST -- fixed CTR label aliases map template labels to product field keys
        {
            ["Child(Age 14+)"] = "child_14_plus",
            ["Child(Age 6-13)"] = "child_6_13",
            ["Child(Age 2-5)"] = "child_2_5",
            ["Child(Under Age 2)"] = "child_under_2",
            ["Child(Stillborn)"] = "child_stillborn",
            ["Escalation %"] = "escalation_pct",
            ["Pre-Ex (Before)"] = "pre_ex_before",
            ["Pre-Ex (After)"] = "pre_ex_after",
            ["Death & LSDB Paid Up Benefits"] = "death_and_lsdb_paid_up_benefits",
            ["Maximum No of Spouses"] = "maximum_no_of_spouses",
            ["Initial Period"] = "initial_period_months",
            ["Parents In-Law"] = "parents_in_law",
            ["Maximum Cover Amount"] = "maximum_cover_amount",
            ["Maximum Cover"] = "maximum_cover",
            ["Definition of Disability"] = "definition_of_disability",
            ["Disability Definition"] = "disability_definition"
        });

    public static IReadOnlySet<string> SkipLabels { get; } =
        new HashSet<string> // standards-allow: HARDCODED_LIST -- fixed CatInput identity labels are written by dedicated category logic
        {
            "Category",
            "Category Name",
            "Category Flag"
        };

    public static IReadOnlySet<string> TextLabels { get; } =
        new HashSet<string> // standards-allow: HARDCODED_LIST -- fixed CTR template labels classify unmodeled text cells
        {
            "cover type",
            "product option",
            "conversion option structure",
            "definition of disability",
            "disability definition",
            "ctc definition",
            "reduction period",
            "reinstatement period",
            "tax options",
            "escalation type",
            "waiting period",
            "backdating",
            "pre-ex (before)",
            "pre-ex (after)",
            "initial period",
            "payment period",
            "payment type",
            "family unit",
            "benefit structure main",
            "benefit structure age bands",
            "table ages",
            "benefit structure categories",
            "table categories",
            "express over gla option",
            "category split options",
            "table detail parents",
            "table detail family",
            "conversion option"
        };

    public static IReadOnlySet<string> BoolLabels { get; } =
        new HashSet<string> // standards-allow: HARDCODED_LIST -- fixed CTR template labels classify unmodeled boolean cells
        {
            "deferred retirals",
            "cover net of tax",
            "pensioner category",
            "paid up benefits",
            "death paid up benefits",
            "lsdb paid up benefits",
            "death & lsdb paid up benefits",
            "reinstatement of gla cover",
            "spread initial year cost",
            "initial year cost spread already",
            "waiver included?",
            "employer waiver",
            "employee waiver",
            "parents",
            "parents in-law",
            "extended family",
            "extended parent dist available",
            "extended family dist available",
            "cover to continue",
            "waiver",
            "deferred retirement age known"
        };

    public static IReadOnlyList<string> NumberHints { get; } =
        new[] // standards-allow: HARDCODED_LIST -- fixed CTR label fragments identify numeric placeholder columns
        {
            "%",
            "amount",
            "cover",
            "multiple",
            "nra",
            "age",
            "period",
            "number",
            "no of",
            "layer",
            "perc",
            "salary",
            "proportion",
            "maximum",
            "nominal",
            "spouses"
        };
}
