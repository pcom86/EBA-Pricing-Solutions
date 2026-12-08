#nullable enable

using System.IO.Compression;
using System.Text.RegularExpressions;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Import;

public sealed class CtrDownloadBuilder(ProductRegistry products)
{
    public CtrDownloadFile Current(AppState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var quote = state.ActiveQuote;
        var name = $"{Slug(state.Scheme.Details.SchemeName)}_{Slug(quote.Name)}.ctr";
        return new CtrDownloadFile(name, BuildQuote(state, quote));
    }

    public CtrDownloadFile All(AppState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var baseName = Slug(state.Scheme.Details.SchemeName);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var quote in state.Quotes)
            {
                var name = UniqueName($"{baseName}_{Slug(quote.Name)}", used);
                var content = BuildQuote(state, quote);
                var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                using var target = entry.Open();
                target.Write(content);
            }
        }
        return new CtrDownloadFile($"{baseName}_quotes.zip", output.ToArray());
    }

    private byte[] BuildQuote(AppState state, Quote quote)
    {
        var detached = new Quote(
            quote.Name, quote.Scheme.Copy(), quote.Benefits.Copy(),
            quote.Members.Copy(), quote.CategoryState);
        // Python captures a fresh final snapshot for each export; keep the stored one intact.
        if (detached.Members.Lineage is { } lineage)
            lineage.FinalSnapshot = null;
        using var output = new MemoryStream();
        CtrExport.ExportCtr(state, detached, products, output);
        return output.ToArray();
    }

    private static string UniqueName(string stem, HashSet<string> used)
    {
        var name = $"{stem}.ctr";
        var suffix = 2;
        while (!used.Add(name))
            name = $"{stem}_{suffix++}.ctr";
        return name;
    }

    private static string Slug(string? text)
    {
        var slug = Regex.Replace(text ?? string.Empty, "[^A-Za-z0-9]+", "_").Trim('_');
        return slug.Length == 0 ? "scheme" : slug;
    }
}
