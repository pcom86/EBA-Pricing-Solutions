#nullable enable

namespace TenderTool.Tests;

internal static class TestRepositoryRoot
{
    private static readonly string[] SolutionDirectoryNames = ["dotnet", "blazor"];
    private static readonly string[] RequiredSharedDirectories =
    [
        Path.Combine("shared", "master-data", "category"),
        Path.Combine("shared", "master-data", "orb"),
        Path.Combine("shared", "test-fixtures")
    ];

    public static string Find() => FindFrom(AppContext.BaseDirectory).RepositoryRoot;

    public static string FindSolutionRoot() => FindFrom(AppContext.BaseDirectory).SolutionRoot;

    internal static (string RepositoryRoot, string SolutionRoot) FindFrom(string startDirectory)
    {
        for (DirectoryInfo? directory = new(startDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            var repositoryRoot = directory.FullName;
            var solutionRoot = FindSolutionRoot(repositoryRoot);
            if (solutionRoot is not null
                && RequiredSharedDirectories.All(relativePath =>
                    Directory.Exists(Path.Combine(repositoryRoot, relativePath))))
            {
                return (repositoryRoot, solutionRoot);
            }
        }

        throw new DirectoryNotFoundException(
            $"TenderTool repository root was not found above {startDirectory}; expected dotnet/TenderTool.sln or blazor/TenderTool.sln and shared master-data/test-fixture directories.");
    }

    private static string? FindSolutionRoot(string repositoryRoot)
    {
        foreach (var solutionDirectory in SolutionDirectoryNames)
        {
            var path = Path.Combine(repositoryRoot, solutionDirectory);
            if (File.Exists(Path.Combine(path, "TenderTool.sln")))
                return path;
        }

        return null;
    }

    public static string SharedCategoryFile(string filename) =>
        Path.Combine("shared", "master-data", "category", filename);

    public static string SharedOrbFile(string filename) =>
        Path.Combine("shared", "master-data", "orb", filename);

    public static string SharedGoldenFile =>
        Path.Combine("shared", "test-fixtures", "sample_state.ttgolden");
}
