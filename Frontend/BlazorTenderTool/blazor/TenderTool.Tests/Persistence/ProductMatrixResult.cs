#nullable enable

namespace TenderTool.Tests.Persistence;

internal sealed record ProductMatrixResult(
    int Products,
    int Variants,
    int ExpectedKeys,
    int CoveredKeys,
    int MissingKeys,
    int DuplicateKeys,
    int InvalidKeys,
    int SaveLoadDifferences,
    int AutosaveDifferences,
    int CopyDifferences,
    int PortDifferences);
