#nullable enable

using System.Globalization;
using Parquet;
using Parquet.Schema;

namespace TenderTool.Infrastructure.Products;

internal sealed class ReferenceParquetTable
{
    public required IReadOnlyList<string> Columns { get; init; }
    public required IReadOnlyList<ReferenceParquetRow> Rows { get; init; }

    public static async Task<ReferenceParquetTable> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var source = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan
        });
        return await ReadAsync(source, cancellationToken);
    }

    public static async Task<ReferenceParquetTable> ReadAsync(Stream source, CancellationToken cancellationToken)
    {
        await using var reader = await ParquetReader.CreateAsync(source, cancellationToken: cancellationToken);
        var fields = reader.Schema.DataFields;
        var rows = new List<ReferenceParquetRow>();
        for (var index = 0; index < reader.RowGroupCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var group = reader.OpenRowGroupReader(index);
            var count = checked((int)group.RowCount);
            var columns = new Dictionary<string, string?[]>(StringComparer.Ordinal);
            foreach (var field in fields)
            {
                columns.Add(field.Name, await ReadColumnAsync(group, field, count, cancellationToken));
            }

            for (var row = 0; row < count; row++)
            {
                rows.Add(new ReferenceParquetRow(columns.ToDictionary(
                    column => column.Key, column => column.Value[row], StringComparer.Ordinal)));
            }
        }

        return new ReferenceParquetTable { Columns = fields.Select(field => field.Name).ToArray(), Rows = rows };
    }

    public void RequireColumns(IReadOnlyList<string> required)
    {
        var missing = required.Where(column => !Columns.Contains(column, StringComparer.Ordinal)).ToArray();
        if (missing.Length != 0)
        {
            throw new InvalidDataException($"Local reference Parquet schema is missing: {string.Join(", ", missing)}.");
        }
    }

    private static async Task<string?[]> ReadColumnAsync(
        ParquetRowGroupReader group, DataField field, int count, CancellationToken cancellationToken)
    {
        if (field.ClrType == typeof(ReadOnlyMemory<char>))
        {
            var values = new string?[count];
            await group.ReadAsync(field, values.AsMemory(), cancellationToken: cancellationToken);
            return values;
        }

        if (field.ClrType == typeof(long))
        {
            var values = new long?[count];
            await group.ReadAsync<long>(field, values.AsMemory(), cancellationToken: cancellationToken);
            return values.Select(value => value?.ToString(CultureInfo.InvariantCulture)).ToArray();
        }

        if (field.ClrType == typeof(double))
        {
            var values = new double?[count];
            await group.ReadAsync<double>(field, values.AsMemory(), cancellationToken: cancellationToken);
            return values.Select(value => value?.ToString("R", CultureInfo.InvariantCulture)).ToArray();
        }

        if (field.ClrType == typeof(bool))
        {
            var values = new bool?[count];
            await group.ReadAsync<bool>(field, values.AsMemory(), cancellationToken: cancellationToken);
            return values.Select(value => value?.ToString()).ToArray();
        }

        throw new InvalidDataException($"Unsupported local reference column type '{field.ClrType}' for '{field.Name}'.");
    }
}
