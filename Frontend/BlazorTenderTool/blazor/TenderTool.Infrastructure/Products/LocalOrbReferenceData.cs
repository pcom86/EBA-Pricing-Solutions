#nullable enable

using TenderTool.Domain.Orb;

namespace TenderTool.Infrastructure.Products;

public sealed class LocalOrbReferenceData : IOrbMasterReferenceData
{
    private readonly IReadOnlyList<OrbFieldInfo> _fields;
    private readonly IReadOnlyList<OrbOptionGroup> _groups;

    private LocalOrbReferenceData(IReadOnlyList<OrbFieldInfo> fields, IReadOnlyList<OrbOptionGroup> groups)
    {
        _fields = fields;
        _groups = groups;
    }

    public IReadOnlyList<OrbFieldInfo> GetFields() => _fields;

    public IReadOnlyList<OrbOptionGroup> GetOptionGroups() => _groups;

    public static Task<LocalOrbReferenceData> LoadAsync(
        string path, string contentRoot, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return LoadAsync(new FileStream(path: Path.GetFullPath(path, contentRoot),
            new FileStreamOptions
            {
                Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan
            }), cancellationToken);
    }

    public static async Task<LocalOrbReferenceData> LoadAsync(
        Stream source, CancellationToken cancellationToken = default)
    {
        var table = await ReferenceParquetTable.ReadAsync(source, cancellationToken);
        // standards-allow: HARDCODED_LIST -- Parquet schema columns, not business values.
        table.RequireColumns(["record_type", "key", "group", "order", "value", "label", "section", "notes"]);
        var fields = table.Rows.Where(row => row.Required("record_type") == "field").Select(row =>
            new OrbFieldInfo(row.Required("key"), row.Required("value"), row.Optional("group"),
                row.Optional("label"), row.Optional("section"), row.Optional("notes"))).ToArray();
        var options = table.Rows.Where(row => row.Required("record_type") == "option")
            .Select(row => (Group: row.Required("group"), Order: row.Integer("order"), Value: row.Required("value")))
            .OrderBy(row => row.Order).ToArray();
        if (fields.Length == 0 || options.Length == 0
            || fields.GroupBy(field => field.Key, StringComparer.Ordinal).Any(group => group.Skip(1).Any())
            || options.GroupBy(row => (row.Group, row.Order)).Any(group => group.Skip(1).Any()))
            throw new InvalidDataException("ORB reference data has missing or duplicate fields or option orders.");

        var groups = options.GroupBy(row => row.Group, StringComparer.Ordinal)
            .Select(group => new OrbOptionGroup(group.Key, Array.AsReadOnly(group.Select(row => row.Value).ToArray())))
            .ToArray();
        return new LocalOrbReferenceData(Array.AsReadOnly(fields), Array.AsReadOnly(groups));
    }
}
