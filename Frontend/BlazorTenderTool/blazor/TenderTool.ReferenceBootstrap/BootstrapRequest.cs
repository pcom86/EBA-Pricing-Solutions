#nullable enable

namespace TenderTool.ReferenceBootstrap;

public sealed record BootstrapRequest(
    string SnapshotPath,
    string ChecksumPath,
    string DatabasePath,
    string Actor,
    string Reason);
