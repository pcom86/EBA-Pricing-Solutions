#nullable enable

namespace TenderTool.Tests;

public sealed class TestRepositoryRootTests
{
    [Theory]
    [InlineData("dotnet")]
    [InlineData("blazor")]
    public void FindSupportsStandaloneAndImportedLayouts(string solutionDirectory)
    {
        var workspace = Path.Combine(Path.GetTempPath(), $"tender-tool-root-{Guid.NewGuid():N}");
        var repositoryRoot = Path.Combine(workspace, "tool");
        var solutionRoot = Path.Combine(repositoryRoot, solutionDirectory);
        var startDirectory = Path.Combine(solutionRoot, "TenderTool.Tests", "bin", "Release", "net8.0");

        try
        {
            Directory.CreateDirectory(startDirectory);
            Directory.CreateDirectory(Path.Combine(repositoryRoot, "shared", "master-data", "category"));
            Directory.CreateDirectory(Path.Combine(repositoryRoot, "shared", "master-data", "orb"));
            Directory.CreateDirectory(Path.Combine(repositoryRoot, "shared", "test-fixtures"));
            File.WriteAllText(Path.Combine(solutionRoot, "TenderTool.sln"), "");

            var found = TestRepositoryRoot.FindFrom(startDirectory);

            Assert.Equal(repositoryRoot, found.RepositoryRoot);
            Assert.Equal(solutionRoot, found.SolutionRoot);
        }
        finally
        {
            if (Directory.Exists(workspace))
                Directory.Delete(workspace, recursive: true);
        }
    }

    [Fact]
    public void FindRejectsAPathWithoutSharedDataAndFixtureDirectories()
    {
        var workspace = Path.Combine(Path.GetTempPath(), $"tender-tool-root-{Guid.NewGuid():N}");
        var solutionRoot = Path.Combine(workspace, "blazor");
        var startDirectory = Path.Combine(solutionRoot, "TenderTool.Tests", "bin", "Release", "net8.0");

        try
        {
            Directory.CreateDirectory(startDirectory);
            File.WriteAllText(Path.Combine(solutionRoot, "TenderTool.sln"), "");

            Assert.Throws<DirectoryNotFoundException>(
                () => TestRepositoryRoot.FindFrom(startDirectory));
        }
        finally
        {
            if (Directory.Exists(workspace))
                Directory.Delete(workspace, recursive: true);
        }
    }
}
