#nullable enable

namespace TenderTool.Domain.Claims;

public sealed record ClaimsFinding(
    string Code,
    ClaimsFindingSeverity Severity,
    string ProductCode,
    string Message,
    string? Insurer = null,
    DateOnly? Start = null,
    DateOnly? End = null);
