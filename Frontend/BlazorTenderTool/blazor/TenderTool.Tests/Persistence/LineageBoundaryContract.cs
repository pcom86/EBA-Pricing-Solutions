#nullable enable

namespace TenderTool.Tests.Persistence;

internal static class LineageBoundaryContract
{
    public static readonly string[] ApprovedAppendApis =
    [
        "AppendChangeEvent", "AppendStructuralEvent", "AppendSuggestionDecisionEvent"
    ];

    public static readonly string[] AccessSites =
    [
        @"TenderTool.Application\Members\MasterCensusImporter.cs | MasterCensusImporter | Import | AppendStructuralEvent | 1",
        @"TenderTool.Application\Members\MemberBookCopy.cs | MemberBookCopy | CopyFrom | AppendStructuralEvent | 1",
        @"TenderTool.Application\Members\MemberCleanup.cs | MemberCleanup | ApplySuggestion | AppendSuggestionDecisionEvent | 1",
        @"TenderTool.Application\Members\MemberCleanup.cs | MemberCleanup | Clear | AppendStructuralEvent | 1",
        @"TenderTool.Application\Members\MemberCleanup.cs | MemberCleanup | RemoveDuplicate | AppendStructuralEvent | 1",
        @"TenderTool.Application\Members\MemberSheetCopy.cs | MemberSheetCopy | Copy | AppendStructuralEvent | 1",
        @"TenderTool.Application\Members\MemberSheetEditor.cs | MemberSheetEditor | ApplyRow | AppendChangeEvent | 1",
        @"TenderTool.Application\Members\MemberSheetEditor.cs | MemberSheetEditor | ApplyRow | AppendStructuralEvent | 1",
        @"TenderTool.Application\Members\MemberSheetEditor.cs | MemberSheetEditor | RemoveRow | AppendStructuralEvent | 1",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | AppendEvent | Add | 1",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | AppendEvent | get_Changes | 1",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | AppendChangeEvent | AppendEvent | 1",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | AppendChangeEvent | NewEvent | 1",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | AppendStructuralEvent | AppendEvent | 1",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | AppendStructuralEvent | NewEvent | 1",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | AppendSuggestionDecisionEvent | AppendEvent | 1",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | AppendSuggestionDecisionEvent | NewEvent | 1",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | ChangeEventCount | get_Changes | 1",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | ChangeEvents | get_Changes | 1",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | EnsureQuoteLineage | Add | 1",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | EnsureQuoteLineage | get_Changes | 2",
        @"TenderTool.Domain\Core\MemberLineage.cs | MemberLineage | VerifyChangeEvents | get_Changes | 1",
        @"TenderTool.Domain\Core\MemberLineageReplay.cs | MemberLineageReplay | ReplayMaster | get_Changes | 1",
        @"TenderTool.Domain\Quotes\MemberCensus.cs | MemberCensus | CopyLineage | Add | 1",
        @"TenderTool.Domain\Quotes\MemberCensus.cs | MemberCensus | CopyLineage | get_Changes | 2",
        @"TenderTool.Infrastructure\Persistence\LegacyPythonStateAdapter.cs | LegacyPythonStateAdapter | ToLegacyBaseline | AddRange | 1",
        @"TenderTool.Infrastructure\Persistence\LegacyPythonStateAdapter.cs | LegacyPythonStateAdapter | ToLegacyBaseline | get_Changes | 2",
        @"TenderTool.Infrastructure\Persistence\LineageStore.cs | LineageStore | ChangesFromParquetBytesAsync | AddRange | 1",
        @"TenderTool.Infrastructure\Persistence\StateContainerDocument.cs | StateContainerDocument | AddQuoteLineage | get_Changes | 1",
        @"TenderTool.Infrastructure\Persistence\StateContainerDocument.cs | StateContainerDocument | RestoreQuoteLineage | Add | 1",
        @"TenderTool.Infrastructure\Persistence\StateContainerDocument.cs | StateContainerDocument | RestoreQuoteLineage | get_Changes | 1",
        @"TenderTool.Infrastructure\Persistence\StateLineagePersistence.cs | StateLineagePersistence | AddChangesAsync | get_Changes | 1",
        @"TenderTool.Infrastructure\Persistence\StateLineagePersistence.cs | StateLineagePersistence | ReadInitialAsync | Add | 1",
        @"TenderTool.Infrastructure\Persistence\StateMemberMapper.cs | StateMemberMapper | FromDocument | Add | 1",
        @"TenderTool.Infrastructure\Persistence\StateMemberMapper.cs | StateMemberMapper | FromDocument | get_Changes | 1",
        @"TenderTool.Infrastructure\Persistence\StateMemberMapper.cs | StateMemberMapper | ToDocument | get_Changes | 1"
    ];
}
