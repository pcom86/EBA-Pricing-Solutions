using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Products;
using TenderTool.StateGraph;

if (args.Length != 1)
    throw new ArgumentException("Supply the output markdown path.");

var nodes = ReachableStateGraph.DiscoverPersistenceRoot();
var root = FindWebRoot();
using var settings = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "appsettings.json")));
var files = settings.RootElement.GetProperty("ProductReferenceFiles").Deserialize<LocalProductReferenceFiles>()
    ?? throw new InvalidDataException("Missing product reference files.");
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
