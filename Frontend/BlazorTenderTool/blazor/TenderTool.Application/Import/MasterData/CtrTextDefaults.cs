#nullable enable

using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace TenderTool.Application.Import.MasterData;

public static class CtrTextDefaults
{
    public static IReadOnlyDictionary<string, string> Values { get; } =
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string> // standards-allow: HARDCODED_LIST -- Python CTR placeholder dropdown values are centralized here for future master-data replacement
        {
            ["cover type"] = "Multiple",
            ["escalation type"] = "None",
            ["disability definition"] = "Own Occupation",
            ["definition of disability"] = "Own Occupation",
            ["ctc definition"] = "Total Package",
            ["payment period"] = "Monthly",
            ["payment type"] = "Monthly",
            ["reduction period"] = "None",
            ["product option"] = "Standard",
            ["reinstatement period"] = "None",
            ["tax options"] = "Taxable",
            ["waiting period"] = "None",
            ["backdating"] = "No",
            ["pre-ex (before)"] = "None",
            ["pre-ex (after)"] = "None",
            ["initial period"] = "None",
            ["conversion option structure"] = "Standard",
            ["conversion option"] = "No",
            ["table detail parents"] = "Standard",
            ["table detail family"] = "Standard",
            ["family unit"] = "Standard",
            ["benefit structure main"] = "Standard",
            ["benefit structure age bands"] = "Standard",
            ["table ages"] = "Standard",
            ["benefit structure categories"] = "Standard",
            ["table categories"] = "Standard",
            ["express over gla option"] = "No",
            ["category split options"] = "Standard"
        });
}
