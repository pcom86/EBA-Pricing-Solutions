#nullable enable

using TenderTool.Infrastructure.Products;

namespace TenderTool.Infrastructure.PricingApi;

/// <summary>
/// Loads product and ORB reference data from the pricing API instead of local
/// master-data files. Row mapping and validation reuse the local loaders, so
/// the parsed objects are identical either way.
/// </summary>
public static class ApiReferenceData
{
    private static readonly LocalProductReferenceFiles DatasetNames = new()
    {
        Fields = "category_fields.parquet",
        DetailFields = "category_detail_fields.parquet",
        Dropdowns = "category_dropdowns.parquet",
        KeyedCaps = "category_keyed_caps.parquet",
        CrossFieldRules = "category_cross_field_rules.parquet",
        Defaults = "field_defaults.parquet",
    };

    public static Task<LocalProductReferences> LoadProductsAsync(
        IPricingApiClient api, CancellationToken cancellationToken = default) =>
        LocalProductReferenceLoader.LoadAsync(
            DatasetNames,
            async name => await ReferenceParquetTable.ReadAsync(
                await api.GetReferenceDatasetAsync("category", name, cancellationToken)
                    .ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false),
            cancellationToken);

    public static async Task<LocalOrbReferenceData> LoadOrbAsync(
        IPricingApiClient api, CancellationToken cancellationToken = default) =>
        await LocalOrbReferenceData.LoadAsync(
            await api.GetReferenceDatasetAsync("orb", "orb_master_data.parquet", cancellationToken)
                .ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
}
