#nullable enable

namespace TenderTool.Tests.PricingApi;

/// <summary>
/// Enforces the deployment boundary: the front end reaches the pricing engine
/// only through <see cref="TenderTool.Infrastructure.PricingApi.IPricingApiClient"/>.
/// Any direct reference to the Python engine (paths, modules, subprocesses)
/// inside the Blazor solution fails this test.
/// </summary>
public sealed class FrontendBoundaryTests
{
    private static readonly string[] Forbidden =
    {
        "BackendEngine",
        "pricing_engine",
        "ctr_loader",
        "gap_config",
        "python.exe",
        "python -m",
        ".venv",
        "\"OrbReferenceFile\"",
        "\"ProductReferenceFiles\"",
        "shared\\master-data",
        "shared/master-data",
    };

    [Fact]
    public void Blazor_source_contains_no_engine_references()
    {
        var solutionRoot = FindSolutionRoot();
        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(solutionRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                || file.EndsWith(nameof(FrontendBoundaryTests) + ".cs", StringComparison.Ordinal))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            foreach (var token in Forbidden)
            {
                if (text.Contains(token, StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"{Path.GetRelativePath(solutionRoot, file)}: {token}");
                }
            }
        }

        Assert.True(violations.Count == 0,
            "Engine references found in front-end source:\n" + string.Join("\n", violations));
    }

    private static string FindSolutionRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TenderTool.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName
            ?? throw new InvalidOperationException("Could not locate TenderTool.sln.");
    }
}
