#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Import;

public static class CtrExport
{
    public static string ExportCtr(
        AppState state,
        Quote quote,
        ProductRegistry products,
        string path)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(quote);
        ArgumentNullException.ThrowIfNull(products);
        ArgumentException.ThrowIfNullOrEmpty(path);

        Export(state, quote, products, sheets => CtrWorkbookWriter.Write(path, sheets));
        return path;
    }

    public static void ExportCtr(
        AppState state,
        Quote quote,
        ProductRegistry products,
        Stream destination)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(quote);
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(destination);
        Export(state, quote, products, sheets => CtrWorkbookWriter.Write(destination, sheets));
    }

    private static void Export(
        AppState state,
        Quote quote,
        ProductRegistry products,
        Action<IReadOnlyList<CtrWorkbookWriter.WorkbookSheet>> write)
    {
        EnsureProductDependencies(quote);

        var memberBook = CtrExportSteps.MemberBook(quote.Members);
        var lineage = MemberLineage.EnsureQuoteLineage(quote.Members.Lineage);
        quote.Members.Lineage = lineage;
        var capture = new QuoteLineage
        {
            SourceDatasetId = lineage.SourceDatasetId,
            QuoteDatasetId = lineage.QuoteDatasetId,
            CreatedAt = lineage.CreatedAt
        };
        lineage.FinalSnapshot = MemberLineage.CaptureFinalSnapshot(capture, memberBook, "ctr_export");
        EnsureValidSnapshot(lineage, memberBook, "before export");
        var beforeHash = MemberLineage.HashMemberBook(memberBook);

        write(CtrExportSteps.BuildSheets(state, quote, products));

        var afterMemberBook = CtrExportSteps.MemberBook(quote.Members);
        if (MemberLineage.HashMemberBook(afterMemberBook) != beforeHash)
        {
            throw new InvalidOperationException(
                "CTR export mutated the Final member dataset.");
        }

        EnsureValidSnapshot(lineage, afterMemberBook, "after export");
    }

    private static void EnsureProductDependencies(Quote quote)
    {
        var issues = ProductAvailability.ValidateProductDependencies(quote);
        if (issues.Count == 0)
        {
            return;
        }

        throw new CtrExportBlockedException(
            $"CTR export blocked: {string.Join(" ", issues.Select(issue => issue.Message))}");
    }

    private static void EnsureValidSnapshot(
        QuoteLineage lineage,
        System.Collections.Generic.IReadOnlyDictionary<
            string,
            System.Collections.Generic.IEnumerable<MemberLineageRow?>> memberBook,
        string stage)
    {
        if (!MemberLineage.VerifyFinalSnapshot(lineage, memberBook))
        {
            throw new InvalidOperationException(
                $"CTR export: Final member-book snapshot failed verification {stage}.");
        }
    }
}
