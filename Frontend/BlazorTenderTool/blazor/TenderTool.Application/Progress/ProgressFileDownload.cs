#nullable enable

namespace TenderTool.Application.Progress;

public sealed record ProgressFileDownload(string FileName, byte[] Content);
