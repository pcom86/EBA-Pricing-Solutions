#nullable enable

using System.IO.Compression;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Import;

public sealed class CheckerPackageBuilder(
    ProductRegistry products, CategoryMasterData masterData, OrbMasterData orbData)
{
    public CtrDownloadFile Current(AppState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var quote = state.ActiveQuote;
        var ctr = new CtrDownloadBuilder(products).Current(state);
        using var workbook = new MemoryStream();
        CtrWorkbookWriter.Write(workbook,
        [
            CheckerSummary.Create(state, quote),
            CheckerMemberChanges.Create(quote.Members),
            CheckerFindings.Create(state, quote, masterData, orbData),
            CheckerConfiguration.Create(state, quote, products, orbData)
        ]);
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, ctr.FileName, ctr.Content);
            WriteEntry(archive, "Checker Review.xlsx", workbook.ToArray());
        }
        return new CtrDownloadFile(
            Path.GetFileNameWithoutExtension(ctr.FileName) + "_checker.zip", output.ToArray());
    }

    private static void WriteEntry(ZipArchive archive, string name, byte[] content)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = CtrWorkbookWriter.ZipEntryTimestamp;
        using var stream = entry.Open();
        stream.Write(content);
    }
}
