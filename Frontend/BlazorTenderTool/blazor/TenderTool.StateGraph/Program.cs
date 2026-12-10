using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Products;
using TenderTool.StateGraph;

if (args.Length != 1)
    throw new ArgumentException("Supply the output markdown path.");

var nodes = ReachableStateGraph.DiscoverPersistenceRoot();
var root = FindWebRoot();
// This tool must run without the pricing API, so it reads master data directly.
var categoryDir = Path.GetFullPath(
    Path.Combine(root, "..", "..", "shared", "master-data", "category"));
var files = new LocalProductReferenceFiles
{
    Fields = Path.Combine(categoryDir, "category_fields.parquet"),
    DetailFields = Path.Combine(categoryDir, "category_detail_fields.parquet"),
    Dropdowns = Path.Combine(categoryDir, "category_dropdowns.parquet"),
    KeyedCaps = Path.Combine(categoryDir, "category_keyed_caps.parquet"),
    CrossFieldRules = Path.Combine(categoryDir, "category_cross_field_rules.parquet"),
    Defaults = Path.Combine(categoryDir, "field_defaults.parquet"),
};
var references = await LocalProductReferenceLoader.LoadAsync(files, root);
using var provider = new ServiceCollection().AddLocalProducts(references).BuildServiceProvider();
File.WriteAllText(args[0], StateGraphManifest.Render(nodes, provider.GetRequiredService<ProductRegistry>()));
return 0;

static string FindWebRoot()
{
    for (DirectoryInfo? directory = new(AppContext.BaseDirectory);
         directory is not null;
         directory = directory.Parent)
    {
        foreach (var solutionDirectory in new[] { "dotnet", "blazor" })
        {
            var solutionRoot = Path.Combine(directory.FullName, solutionDirectory);
            if (File.Exists(Path.Combine(solutionRoot, "TenderTool.sln")))
            {
                var webRoot = Path.Combine(solutionRoot, "TenderTool.Web");
                if (Directory.Exists(webRoot))
                    return webRoot;
            }
        }
    }

    throw new DirectoryNotFoundException(
        $"TenderTool web project was not found above {AppContext.BaseDirectory}.");
}
