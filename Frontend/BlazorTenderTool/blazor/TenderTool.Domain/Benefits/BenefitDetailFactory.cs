#nullable enable

using TenderTool.Domain.Orb;
using TenderTool.Domain.Quotes;

namespace TenderTool.Domain.Benefits;

public static class BenefitDetailFactory
{
    public static IBenefitValue? NewDetail(string? productCode) =>
        productCode switch
        {
            "GIP" => new GipTipBenefit(),
            "TIP" => new GipTipBenefit(),
            "Extended Family Cover" => new ExtFcBenefit(),
            "GLA" => new OrbProductDetail(),
            "LSDB" => new OrbProductDetail(),
            "CI" => new OrbProductDetail(),
            _ => null
        };
}
