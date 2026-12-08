#nullable enable

namespace TenderTool.Application.Import;

public sealed record CtrDownloadFile(string FileName, byte[] Content);
