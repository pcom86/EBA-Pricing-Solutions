#nullable enable

using Microsoft.Extensions.DependencyInjection;
using Parquet;
using Parquet.Schema;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests;

namespace TenderTool.Tests.Progress;

public sealed class LocalProductReferenceTests : IDisposable
{
    private readonly string _temporaryFile = Path.GetTempFileName();

    [Fact]
    public async Task RealLocalSourcesComposeAllCanonicalProductsAndDriveTheirDefaults()
    {
        var references = await LoadRealAsync();
        using var provider = new ServiceCollection().AddLocalProducts(references).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();

        Assert.Equal(15, registry.Products.Count);
        Assert.All(registry.Products, product => Assert.NotNull(product.New()));
        var gla = Assert.IsType<Gla>(registry.Get("GLA"));
        Assert.Equal(references.Fields.Single(row => row.ProductCode == gla.Code
            && row.FieldKey == "cover_type").Default, Assert.IsType<GlaCategory>(gla.New()).CoverType);
        Assert.Same(references, provider.GetRequiredService<ICategoryReferenceData>());
        Assert.Same(references, provider.GetRequiredService<IFieldDefaults>());
        Assert.Throws<NotSupportedException>(() =>
            ((IList<CategoryFieldReference>)references.Fields).Clear());
    }

    [Fact]
    public async Task DefaultRowsPreserveSourceOrderUnicodeAndDistinctNullAndEmptyVariants()
    {
        await WriteDefaultsAsync([null, ""], ["caf\u00e9", "second"]);

        var references = await LocalProductReferenceLoader.LoadAsync(
            Files() with { Defaults = _temporaryFile }, Root());
        var defaults = new FieldDefaults(references);

        Assert.Equal(["caf\u00e9", "second"], references.Defaults.Select(row => row.DefaultValue));
        Assert.Null(references.Defaults[0].VariantKey);
        Assert.Equal("", references.Defaults[1].VariantKey);
        Assert.Equal("caf\u00e9", defaults.Default("Synthetic", "synthetic")?.TextValue);
        Assert.Equal("second", defaults.Default("Synthetic", "synthetic", "")?.TextValue);
    }

    [Fact]
    public async Task DuplicateDefaultIdentitiesFailInsteadOfSilentlySelectingOne()
    {
        await WriteDefaultsAsync([null, null], ["first", "second"]);

        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            LocalProductReferenceLoader.LoadAsync(Files() with { Defaults = _temporaryFile }, Root()));

        Assert.Contains("duplicate identities", error.Message);
    }

    [Fact]
    public async Task MissingRequiredColumnsFailEvenForAnEmptyParquetFile()
    {
        await using (var output = File.Create(_temporaryFile))
        await using (var writer = await ParquetWriter.CreateAsync(
            new ParquetSchema(new DataField<string>("unrelated")), output))
        {
        }

        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            LocalProductReferenceLoader.LoadAsync(Files() with { Fields = _temporaryFile }, Root()));

        Assert.Contains("schema is missing", error.Message);
    }

    [Fact]
    public async Task MissingFilesAndCancellationDoNotReturnAnEmptyOrPartialSnapshot()
    {
        await Assert.ThrowsAsync<FileNotFoundException>(() => LocalProductReferenceLoader.LoadAsync(
            Files() with { Fields = _temporaryFile + ".missing" }, Root()));
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            LocalProductReferenceLoader.LoadAsync(Files(), Root(), stop.Token));
    }

    internal static Task<LocalProductReferences> LoadRealAsync() =>
        LocalProductReferenceLoader.LoadAsync(Files(), Root());

    private static LocalProductReferenceFiles Files() => new()
    {
        Fields = TestRepositoryRoot.SharedCategoryFile("category_fields.parquet"),
        DetailFields = TestRepositoryRoot.SharedCategoryFile("category_detail_fields.parquet"),
        Dropdowns = TestRepositoryRoot.SharedCategoryFile("category_dropdowns.parquet"),
        KeyedCaps = TestRepositoryRoot.SharedCategoryFile("category_keyed_caps.parquet"),
        CrossFieldRules = TestRepositoryRoot.SharedCategoryFile("category_cross_field_rules.parquet"),
        Defaults = TestRepositoryRoot.SharedCategoryFile("field_defaults.parquet")
    };

    private static string Root() => TestRepositoryRoot.Find();

    private async Task WriteDefaultsAsync(string?[] variants, string[] defaults)
    {
        var fields = new[]
        {
            new DataField<string>("product_code"), new DataField<string>("field_key"),
            new DataField<string>("variant_key"), new DataField<string>("default_value"),
            new DataField<string>("value_type")
        };
        await using var output = File.Create(_temporaryFile);
        await using var writer = await ParquetWriter.CreateAsync(new ParquetSchema(fields), output);
        using var group = writer.CreateRowGroup();
        await group.WriteAsync(fields[0], new[] { "Synthetic", "Synthetic" });
        await group.WriteAsync(fields[1], new[] { "synthetic", "synthetic" });
        await group.WriteAsync(fields[2], variants);
        await group.WriteAsync(fields[3], defaults);
        await group.WriteAsync(fields[4], new[] { "str", "str" });
    }

    public void Dispose() => File.Delete(_temporaryFile);
}
