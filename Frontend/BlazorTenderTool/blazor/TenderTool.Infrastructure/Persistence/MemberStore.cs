#nullable enable

using Parquet;
using Parquet.Schema;
using TenderTool.Domain.Rules;

namespace TenderTool.Infrastructure.Persistence;

public sealed class MemberStore
{
    public async Task<byte[]> WriteAsync(
        IReadOnlyList<MemberRow> rows,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        using var output = new MemoryStream();
        await using (var writer = await ParquetWriter.CreateAsync(
                   MemberStoreSchema.Schema,
                   output,
                   cancellationToken: cancellationToken))
        {
            using var rowGroup = writer.CreateRowGroup();
            foreach (var field in MemberStoreSchema.Schema.DataFields)
            {
                await WriteColumnAsync(rowGroup, field, rows, cancellationToken);
            }
        }

        return output.ToArray();
    }

    public async Task<IReadOnlyList<MemberRow>> ReadAsync(
        byte[] data,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        using var input = new MemoryStream(data, writable: false);
        await using var reader = await ParquetReader.CreateAsync(input, cancellationToken: cancellationToken);
        foreach (var field in reader.Schema.Fields)
        {
            if (field is not DataField || MemberStoreSchema.FindField(field.Name) is null)
            {
                // Invalid input is handled safely by progress and autosave without exposing archive metadata.
                var name = field.Name.Length <= 128 && !field.Name.Any(
                    character => char.IsControl(character) || character is '/' or '\\')
                    ? field.Name : "<invalid column name>";
                throw new ArgumentException($"member_store: unsupported member column '{name}'");
            }
        }

        var knownFields = reader.Schema.DataFields
            .Select(field => (Source: field, Target: MemberStoreSchema.FindField(field.Name)))
            .Where(item => item.Target is not null)
            .ToArray();
        if (knownFields.Length == 0)
        {
            throw new InvalidDataException("member_store: file has none of the expected member columns");
        }

        var rows = new List<MemberRow>();
        for (var groupIndex = 0; groupIndex < reader.RowGroupCount; groupIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var group = reader.OpenRowGroupReader(groupIndex);
            var groupRows = Enumerable.Range(0, checked((int)group.RowCount))
                .Select(_ => new MemberRow())
                .ToArray();
            foreach (var (sourceField, targetField) in knownFields)
            {
                await ReadColumnAsync(group, sourceField, targetField!, groupRows, cancellationToken);
            }

            rows.AddRange(groupRows);
        }

        return rows;
    }

    private static Task WriteColumnAsync(
        ParquetRowGroupWriter rowGroup,
        DataField field,
        IReadOnlyList<MemberRow> rows,
        CancellationToken cancellationToken) =>
        field.Name switch
        {
            "name" => WriteTextColumnAsync(rowGroup, field, rows, row => row.Name, cancellationToken),
            "member_id" => WriteTextColumnAsync(rowGroup, field, rows, row => row.MemberId, cancellationToken),
            "gender" => WriteTextColumnAsync(rowGroup, field, rows, row => row.Gender, cancellationToken),
            "dob" => WriteTextColumnAsync(rowGroup, field, rows, row => row.Dob, cancellationToken),
            "salary" => WriteDoubleColumnAsync(rowGroup, field, rows, row => row.Salary, cancellationToken),
            "status" => WriteTextColumnAsync(rowGroup, field, rows, row => row.Status, cancellationToken),
            "date_of_disability" => WriteTextColumnAsync(rowGroup, field, rows, row => row.DateOfDisability, cancellationToken),
            "gla_cat" => WriteIntegerColumnAsync(rowGroup, field, rows, row => row.GlaCat, cancellationToken),
            "fc_cat" => WriteIntegerColumnAsync(rowGroup, field, rows, row => row.FcCat, cancellationToken),
            "gip_cat" => WriteIntegerColumnAsync(rowGroup, field, rows, row => row.GipCat, cancellationToken),
            "tip_cat" => WriteIntegerColumnAsync(rowGroup, field, rows, row => row.TipCat, cancellationToken),
            "marital_status" => WriteTextColumnAsync(rowGroup, field, rows, row => row.MaritalStatus, cancellationToken),
            "dob_flag" => WriteTextColumnAsync(rowGroup, field, rows, row => row.DobFlag, cancellationToken),
            "sal_flag" => WriteTextColumnAsync(rowGroup, field, rows, row => row.SalFlag, cancellationToken),
            "master_flag" => WriteTextColumnAsync(rowGroup, field, rows, row => row.MasterFlag, cancellationToken),
            "comment" => WriteTextColumnAsync(rowGroup, field, rows, row => row.Comment, cancellationToken),
            "member_row_id" => WriteTextColumnAsync(rowGroup, field, rows, row => row.MemberRowId, cancellationToken),
            "source_row_number" => WriteIntegerColumnAsync(rowGroup, field, rows, row => row.SourceRowNumber, cancellationToken),
            "row_origin" => WriteTextColumnAsync(rowGroup, field, rows, row => row.RowOrigin, cancellationToken),
            "parent_member_row_id" => WriteTextColumnAsync(rowGroup, field, rows, row => row.ParentMemberRowId, cancellationToken),
            "category_flag" => WriteIntegerColumnAsync(rowGroup, field, rows, row => row.CategoryFlag, cancellationToken),
            "nra" => WriteDoubleColumnAsync(
                rowGroup,
                field,
                rows,
                row => row.Nra is { } nra ? (double)nra : null,
                cancellationToken),
            "hcc_waiver" => WriteTextColumnAsync(rowGroup, field, rows, row => row.HccWaiver, cancellationToken),
            "waiver_pct" => WriteDoubleColumnAsync(rowGroup, field, rows, row => row.WaiverPct, cancellationToken),
            _ => throw new InvalidOperationException($"Unsupported member field '{field.Name}'.")
        };

    private static Task WriteTextColumnAsync(
        ParquetRowGroupWriter rowGroup,
        DataField field,
        IReadOnlyList<MemberRow> rows,
        Func<MemberRow, string?> selector,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var values = rows.Select(row => selector(row) ?? string.Empty).ToArray();
        return rowGroup.WriteAsync(field, values);
    }

    private static Task WriteIntegerColumnAsync(
        ParquetRowGroupWriter rowGroup,
        DataField field,
        IReadOnlyList<MemberRow> rows,
        Func<MemberRow, int?> selector,
        CancellationToken cancellationToken) =>
        rowGroup.WriteAsync<long>(
            field,
            rows.Select(row => (long?)selector(row)).ToArray().AsMemory(),
            cancellationToken: cancellationToken);

    private static Task WriteDoubleColumnAsync(
        ParquetRowGroupWriter rowGroup,
        DataField field,
        IReadOnlyList<MemberRow> rows,
        Func<MemberRow, double?> selector,
        CancellationToken cancellationToken) =>
        rowGroup.WriteAsync<double>(
            field,
            rows.Select(row => NormalizeDouble(selector(row))).ToArray().AsMemory(),
            cancellationToken: cancellationToken);

    private static async Task ReadColumnAsync(
        ParquetRowGroupReader group,
        DataField sourceField,
        DataField targetField,
        MemberRow[] rows,
        CancellationToken cancellationToken)
    {
        if (targetField.Name == "nra" && sourceField.ClrType == typeof(long))
        {
            var values = new long?[rows.Length];
            await group.ReadAsync<long>(sourceField, values.AsMemory(), cancellationToken: cancellationToken);
            for (var index = 0; index < rows.Length; index++)
            {
                rows[index].Nra = values[index];
            }
        }
        else if (targetField.Name is "salary" or "waiver_pct" or "nra")
        {
            var values = new double?[rows.Length];
            await group.ReadAsync<double>(sourceField, values.AsMemory(), cancellationToken: cancellationToken);
            for (var index = 0; index < rows.Length; index++)
            {
                SetDoubleValue(targetField.Name, rows[index], values[index]);
            }
        }
        else if (targetField.ClrType == typeof(long))
        {
            var values = new long?[rows.Length];
            await group.ReadAsync<long>(sourceField, values.AsMemory(), cancellationToken: cancellationToken);
            for (var index = 0; index < rows.Length; index++)
            {
                SetIntegerValue(targetField.Name, rows[index], values[index]);
            }
        }
        else
        {
            var values = new string?[rows.Length];
            await group.ReadAsync(sourceField, values.AsMemory(), cancellationToken: cancellationToken);
            for (var index = 0; index < rows.Length; index++)
            {
                SetTextValue(targetField.Name, rows[index], values[index] ?? string.Empty);
            }
        }
    }

    private static void SetTextValue(string name, MemberRow row, string value)
    {
        switch (name)
        {
            case "name": row.Name = value; break;
            case "member_id": row.MemberId = value; break;
            case "gender": row.Gender = value; break;
            case "dob": row.Dob = value; break;
            case "status": row.Status = value; break;
            case "date_of_disability": row.DateOfDisability = value; break;
            case "marital_status": row.MaritalStatus = value; break;
            case "dob_flag": row.DobFlag = value; break;
            case "sal_flag": row.SalFlag = value; break;
            case "master_flag": row.MasterFlag = value; break;
            case "comment": row.Comment = value; break;
            case "member_row_id": row.MemberRowId = value; break;
            case "row_origin": row.RowOrigin = value; break;
            case "parent_member_row_id": row.ParentMemberRowId = value; break;
            case "hcc_waiver": row.HccWaiver = value; break;
        }
    }

    private static void SetIntegerValue(string name, MemberRow row, long? value)
    {
        int? intValue = value.HasValue ? checked((int)value.Value) : null;
        switch (name)
        {
            case "gla_cat": row.GlaCat = intValue; break;
            case "fc_cat": row.FcCat = intValue; break;
            case "gip_cat": row.GipCat = intValue; break;
            case "tip_cat": row.TipCat = intValue; break;
            case "source_row_number": row.SourceRowNumber = intValue; break;
            case "category_flag": row.CategoryFlag = intValue; break;
        }
    }

    private static void SetDoubleValue(string name, MemberRow row, double? value)
    {
        switch (name)
        {
            case "salary": row.Salary = value; break;
            case "waiver_pct": row.WaiverPct = value; break;
            case "nra": row.Nra = value is { } number ? (decimal)number : null; break;
        }
    }

    private static double? NormalizeDouble(double? value) =>
        value.HasValue && double.IsNaN(value.Value) ? null : value;
}
