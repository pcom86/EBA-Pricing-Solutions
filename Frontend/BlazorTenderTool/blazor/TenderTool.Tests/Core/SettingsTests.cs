#nullable enable

using System.Reflection;
using TenderTool.Domain.Core;

namespace TenderTool.Tests.Core;

public sealed class SettingsTests
{
    [Fact]
    public void DefaultsMatchPortablePythonSettings()
    {
        var settings = new Settings();

        Assert.Equal(SettingsLogLevel.Info, settings.LogLevel);
        Assert.Equal(20, (int)settings.LogLevel);
        Assert.True(settings.LanAuditCopyEnabled);
        Assert.Empty(settings.Notes);
        Assert.Equal(settings, Settings.Resolve());
    }

    [Theory]
    [InlineData("DEBUG", SettingsLogLevel.Debug, 10)]
    [InlineData("info", SettingsLogLevel.Info, 20)]
    [InlineData(" warning ", SettingsLogLevel.Warning, 30)]
    [InlineData("Error", SettingsLogLevel.Error, 40)]
    [InlineData(" CRITICAL ", SettingsLogLevel.Critical, 50)]
    public void RecognizedLogLevelsAreTrimmedAndCaseInsensitive(
        string value, SettingsLogLevel expected, int numericValue)
    {
        var settings = Settings.Resolve(value);

        Assert.Equal(expected, settings.LogLevel);
        Assert.Equal(numericValue, (int)settings.LogLevel);
        Assert.Empty(settings.Notes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void MissingOrEmptyLogLevelUsesInfoWithoutWarning(string? value)
    {
        var settings = Settings.Resolve(value);

        Assert.Equal(SettingsLogLevel.Info, settings.LogLevel);
        Assert.Empty(settings.Notes);
    }

    [Theory]
    [InlineData("loud", "LOUD")]
    [InlineData("  ", "")]
    [InlineData("20", "20")]
    [InlineData(" trace ", "TRACE")]
    public void InvalidLogLevelUsesInfoAndReportsNormalizedValue(
        string value, string normalized)
    {
        var settings = Settings.Resolve(value);

        Assert.Equal(SettingsLogLevel.Info, settings.LogLevel);
        Assert.Equal($"Unknown log level '{normalized}'; using INFO.", Assert.Single(settings.Notes));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("off")]
    [InlineData(" NONE ")]
    [InlineData("Disabled")]
    [InlineData("false")]
    public void EveryPythonDisabledTokenDisablesAuditCopy(string value)
    {
        var settings = Settings.Resolve(lanAuditCopy: value);

        Assert.False(settings.LanAuditCopyEnabled);
        Assert.Equal("LAN autosave audit copy disabled.", Assert.Single(settings.Notes));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("enabled")]
    public void MissingBlankOrNonDisabledDirectiveKeepsAuditCopyEnabled(string? value)
    {
        var settings = Settings.Resolve(lanAuditCopy: value);

        Assert.True(settings.LanAuditCopyEnabled);
        Assert.Empty(settings.Notes);
    }

    [Fact]
    public void ResolutionReturnsIndependentImmutableNotesInPythonOrder()
    {
        var settings = Settings.Resolve("loud", "off");
        var another = Settings.Resolve("loud", "off");

        Assert.Equal(new[]
        {
            "LAN autosave audit copy disabled.",
            "Unknown log level 'LOUD'; using INFO.",
        }, settings.Notes);
        Assert.NotSame(settings.Notes, another.Notes);
        var collection = Assert.IsAssignableFrom<IList<string>>(settings.Notes);
        Assert.Throws<NotSupportedException>(() => collection[0] = "changed");
        Assert.Equal(settings.Notes, another.Notes);
        Assert.All(typeof(Settings).GetProperties(), property => Assert.False(property.CanWrite));
    }

    [Fact]
    public void DefaultsAreRestoredByFreshResolutionWithoutSharedCache()
    {
        var configured = Settings.Resolve("ERROR", "off");
        var defaults = Settings.Resolve();

        Assert.Equal(SettingsLogLevel.Error, configured.LogLevel);
        Assert.False(configured.LanAuditCopyEnabled);
        Assert.Equal(SettingsLogLevel.Info, defaults.LogLevel);
        Assert.True(defaults.LanAuditCopyEnabled);
        Assert.Empty(defaults.Notes);
    }

    [Fact]
    public void TypedConstructionRejectsUndefinedLogLevels()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Settings((SettingsLogLevel)0));
        var settings = new Settings(SettingsLogLevel.Error, false);
        Assert.Equal(SettingsLogLevel.Error, settings.LogLevel);
        Assert.False(settings.LanAuditCopyEnabled);
    }

    [Fact]
    public void DomainSettingsHaveNoStorageOrFrameworkContract()
    {
        Assert.Equal(
            new[] { "LanAuditCopyEnabled", "LogLevel", "Notes" },
            typeof(Settings).GetProperties().Select(property => property.Name).Order().ToArray());
        Assert.Empty(typeof(Settings).GetFields(BindingFlags.Public | BindingFlags.Static));
        var references = typeof(Settings).Assembly.GetReferencedAssemblies();
        Assert.All(references, reference =>
        {
            Assert.StartsWith("System", reference.Name);
            Assert.DoesNotContain("IO.FileSystem", reference.Name);
            Assert.DoesNotContain("Registry", reference.Name);
        });
    }
}
