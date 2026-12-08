#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace TenderTool.Domain.Orb;

public sealed class OrbCategoryBenefit
{
    public OrbCategoryBenefit(int categoryCode)
    {
        CategoryCode = categoryCode;
    }

    public int CategoryCode { get; }

    public Dictionary<string, OrbProductDetail> Products { get; } = new(StringComparer.Ordinal);

    public OrbProductDetail DetailFor(string column)
    {
        ArgumentNullException.ThrowIfNull(column);

        if (!OrbDetails.ProductColumns.Contains(column, StringComparer.Ordinal))
        {
            throw new ArgumentException($"Unknown ORB product column: '{column}'", paramName: null);
        }

        if (!Products.TryGetValue(column, out var detail))
        {
            detail = new OrbProductDetail();
            Products.Add(column, detail);
        }

        return detail;
    }

    public bool IsActive(string column, object? schemeState)
    {
        _ = column;
        _ = schemeState;
        throw new NotImplementedException(
            "Wire this at the UI/page layer via enabled_when, same " +
            "pattern as _apply_giptip_gating / _apply_extfc_gating -- " +
            "do not implement scheme-state lookups inside this module.");
    }
}
