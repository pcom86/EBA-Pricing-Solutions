#nullable enable

using System.Collections.Generic;

namespace TenderTool.Application.Import;

public static class CtrCatinputLayout
{
    public const int MainMaxCol = 252;
    public const int CatRow0 = 3;
    public const int OrbMaxCol = 40;
    public const int OrbRow0 = 26;

    public static IReadOnlyDictionary<int, string> Row1 => CtrCatinputHeaders.Row1;

    public static IReadOnlyDictionary<int, string> Row2 => CtrCatinputHeaders.Row2;

    public static IReadOnlyDictionary<int, string> Row3 => CtrCatinputHeaders.Row3;

    public static IReadOnlyDictionary<int, string> OrbRow25 => CtrCatinputHeaders.OrbRow25;

    public static IReadOnlyDictionary<int, string> OrbRow26 => CtrCatinputHeaders.OrbRow26;

    public static IReadOnlyDictionary<int, string> SchemeDetailsRow2 =>
        CtrSchemeDetailsLayout.Row2;

    public static IReadOnlyDictionary<int, CtrCellValue> SchemeDetailsDefaults =>
        CtrSchemeDetailsLayout.Defaults;

    public static IReadOnlyDictionary<int, CtrCellValue> CategoryInputDefaults =>
        CtrCategoryInputDefaults.Values;
}
