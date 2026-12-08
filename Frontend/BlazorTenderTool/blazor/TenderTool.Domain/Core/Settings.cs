#nullable enable

namespace TenderTool.Domain.Core;

/// <summary>
/// Portable settings semantics from pyside6/core/settings.py. Hosts own destinations, environment
/// access, directory creation, caching and persistence; this value performs no I/O.
/// </summary>
public sealed record Settings
{
    public Settings(
        SettingsLogLevel logLevel = SettingsLogLevel.Info,
        bool lanAuditCopyEnabled = true)
    {
        if (!Enum.IsDefined(logLevel))
        {
            throw new ArgumentOutOfRangeException(nameof(logLevel), logLevel, "Unknown log level.");
        }

        LogLevel = logLevel;
        LanAuditCopyEnabled = lanAuditCopyEnabled;
        Notes = Array.Empty<string>();
    }

    public SettingsLogLevel LogLevel { get; }

    public bool LanAuditCopyEnabled { get; }

    public IReadOnlyList<string> Notes { get; }

    private Settings(SettingsLogLevel logLevel, bool lanAuditCopyEnabled, List<string> notes)
        : this(logLevel, lanAuditCopyEnabled)
    {
        Notes = notes.Count == 0 ? Array.Empty<string>() : notes.AsReadOnly();
    }

    /// <summary>
    /// Resolves supplied values, not process configuration. Only the audit-copy opt-out
    /// policy is interpreted here; a host must validate any destination before using it.
    /// Notes are portable diagnostics, without the desktop environment-variable names.
    /// A fresh default resolution replaces settings; there is no shared cache or store.
    /// </summary>
    public static Settings Resolve(string? logLevel = null, string? lanAuditCopy = null)
    {
        var notes = new List<string>();
        var auditCopyEnabled = lanAuditCopy?.Trim().ToLowerInvariant() is not
            ("0" or "off" or "none" or "disabled" or "false");

        if (!auditCopyEnabled)
        {
            notes.Add("LAN autosave audit copy disabled.");
        }

        // Python defaults empty text before trimming, so whitespace-only text warns.
        var normalizedLevel = string.IsNullOrEmpty(logLevel) ? "INFO" : logLevel.Trim().ToUpperInvariant();
        SettingsLogLevel? resolvedLevel = normalizedLevel switch
        {
            "DEBUG" => SettingsLogLevel.Debug,
            "INFO" => SettingsLogLevel.Info,
            "WARNING" => SettingsLogLevel.Warning,
            "ERROR" => SettingsLogLevel.Error,
            "CRITICAL" => SettingsLogLevel.Critical,
            _ => null,
        };

        if (resolvedLevel is null)
        {
            notes.Add($"Unknown log level '{normalizedLevel}'; using INFO.");
        }

        return new Settings(resolvedLevel ?? SettingsLogLevel.Info, auditCopyEnabled, notes);
    }
}
