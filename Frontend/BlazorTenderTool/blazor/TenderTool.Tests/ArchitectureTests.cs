using TenderTool.Domain;

namespace TenderTool.Tests;

public sealed class ArchitectureTests
{
    [Fact]
    public void DomainAssemblyDoesNotReferenceWebOrInfrastructure()
    {
        var assembly = typeof(AssemblyMarker).Assembly;

        var referencedAssemblies = assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.DoesNotContain("TenderTool.Web", referencedAssemblies);
        Assert.DoesNotContain("TenderTool.Application", referencedAssemblies);
        Assert.DoesNotContain("TenderTool.Infrastructure", referencedAssemblies);
    }

    [Fact]
    public void DomainAssemblyCanBeLoadedIndependently()
    {
        var assembly = typeof(AssemblyMarker).Assembly;

        Assert.Equal("TenderTool.Domain", assembly.GetName().Name);
    }
}
