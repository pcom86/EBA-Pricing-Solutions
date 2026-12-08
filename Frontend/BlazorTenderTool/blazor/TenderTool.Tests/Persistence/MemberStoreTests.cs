#nullable enable

using Parquet;
using Parquet.Schema;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class MemberStoreTests
{
    [Fact]
    public void SchemaUsesMemberRowFieldOrderAndParquetTypes()
    {
        var fields = MemberStoreSchema.Schema.DataFields;

        Assert.Equal(
            [
                "name", "member_id", "gender", "dob", "salary", "status", "date_of_disability",
                "gla_cat", "fc_cat", "gip_cat", "tip_cat", "marital_status", "dob_flag", "sal_flag",
                "master_flag", "comment", "member_row_id", "source_row_number", "row_origin",
                "parent_member_row_id", "category_flag", "nra", "hcc_waiver", "waiver_pct"
            ],
            fields.Select(field => field.Name));
        Assert.Equal(typeof(ReadOnlyMemory<char>), fields[0].ClrType);
        Assert.Equal(typeof(double), fields[4].ClrType);
        Assert.True(fields[4].IsNullable);
        Assert.Equal(typeof(long), fields[7].ClrType);
        Assert.True(fields[7].IsNullable);
        Assert.Equal(typeof(double), fields[21].ClrType);
        Assert.True(fields[21].IsNullable);
        Assert.Equal(typeof(ReadOnlyMemory<char>), fields[22].ClrType);
        Assert.Equal(typeof(double), fields[23].ClrType);
        Assert.True(fields[23].IsNullable);
        Assert.DoesNotContain(fields, field => field.Name == "computed");
    }

    [Fact]
    public async Task WriteAndReadPreserveRowsAndNullableValues()
    {
        var source = new[]
        {
            new MemberRow
            {
                Name = "A Person",
                MemberId = "0012345678901",
                Gender = "F",
                Dob = "1980-01-02",
                Salary = 12345.5,
                Status = "A",
                GlaCat = 1001,
                SourceRowNumber = 4,
                CategoryFlag = 1002,
                Nra = 62.5m,
                HccWaiver = "Yes",
                WaiverPct = 0.25
            },
            new MemberRow(),
            new MemberRow { MemberId = "0000000000002", Salary = double.NaN, GlaCat = null }
        };
        var store = new MemberStore();

        var bytes = await store.WriteAsync(source);
        var result = await store.ReadAsync(bytes);

        Assert.Equal(source.Length, result.Count);
        Assert.Equal("0012345678901", result[0].MemberId);
        Assert.Equal("A Person", result[0].Name);
        Assert.Equal(12345.5, result[0].Salary);
        Assert.Equal(1001, result[0].GlaCat);
        Assert.Equal(4, result[0].SourceRowNumber);
        Assert.Equal(0.25, result[0].WaiverPct);
        Assert.Equal(62.5m, result[0].Nra);
        Assert.True(result[1].IsBlank());
        Assert.Equal("0000000000002", result[2].MemberId);
        Assert.Null(result[2].Salary);
        Assert.Null(result[2].GlaCat);
    }

    [Fact]
    public async Task ReadUsesDefaultsForMissingColumns()
    {
        var nameField = new DataField<string>("name");
        var schema = new ParquetSchema(nameField);
        var bytes = await WriteParquetAsync(
            schema,
            (nameField, ["Known"]));

        var rows = await new MemberStore().ReadAsync(bytes);

        var row = Assert.Single(rows);
        Assert.Equal("Known", row.Name);
        Assert.Equal(string.Empty, row.MemberId);
        Assert.Null(row.Salary);
    }

    [Theory]
    [InlineData("future_member_identifier", "string")]
    [InlineData("ch05_unknown_member", "numeric")]
    [InlineData("salary_v2", "nullable")]
    [InlineData("unknown_binary", "binary")]
    [InlineData("Member_ID", "string")]
    [InlineData("computed", "string")]
    public async Task ReadRejectsUnknownColumnsBeforeReadingValues(string column, string kind)
    {
        var bytes = await WriteUnknownColumnAsync(column, kind);
        var exception = await Assert.ThrowsAsync<ArgumentException>(() => new MemberStore().ReadAsync(bytes));

        Assert.Equal($"member_store: unsupported member column '{column}'", exception.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_MEMBER_VALUE", exception.ToString());
        Assert.DoesNotContain("ADJACENT_MEMBER_VALUE", exception.ToString());
    }

    [Fact]
    public async Task ReadAcceptsReorderedKnownColumnsAndNullableSalary()
    {
        var salary = new DataField<double>("salary", nullable: true);
        var name = new DataField<string>("name");
        using var output = new MemoryStream();
        await using (var writer = await ParquetWriter.CreateAsync(new ParquetSchema(salary, name), output))
        {
            using var group = writer.CreateRowGroup();
            await group.WriteAsync<double>(salary, new double?[] { 1234.5, null }.AsMemory());
            await group.WriteAsync(name, new[] { "First", "Second" });
        }

        var rows = await new MemberStore().ReadAsync(output.ToArray());
        Assert.Equal(1234.5, rows[0].Salary);
        Assert.Null(rows[1].Salary);
        Assert.Equal("Second", rows[1].Name);
    }

    [Fact]
    public async Task ReadConvertsLegacyIntegerNraColumn()
    {
        var nra = new DataField<long>("nra", nullable: true);
        using var output = new MemoryStream();
        await using (var writer = await ParquetWriter.CreateAsync(new ParquetSchema(nra), output))
        {
            using var group = writer.CreateRowGroup();
            await group.WriteAsync<long>(nra, new long?[] { 65, null }.AsMemory());
        }

        var rows = await new MemberStore().ReadAsync(output.ToArray());

        Assert.Equal(65m, rows[0].Nra);
        Assert.Null(rows[1].Nra);
    }

    [Fact]
    public async Task ReadRejectsWrongTypeForKnownSalary()
    {
        var salary = new DataField<string>("salary");
        var bytes = await WriteParquetAsync(new ParquetSchema(salary), (salary, ["not-a-number"]));

        await Assert.ThrowsAsync<ArgumentException>(() => new MemberStore().ReadAsync(bytes));
    }

    [Fact]
    public async Task UnknownColumnIsRejectedBeforeCorruptedPagesAreDecoded()
    {
        var bytes = await WriteUnknownColumnAsync("future_member_identifier", "string");
        var footerLength = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 8, 4));
        Array.Clear(bytes, 4, bytes.Length - footerLength - 12);

        var error = await Assert.ThrowsAsync<ArgumentException>(() => new MemberStore().ReadAsync(bytes));

        Assert.Equal("member_store: unsupported member column 'future_member_identifier'", error.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_MEMBER_VALUE", error.ToString());
    }

    [Fact]
    public async Task UnknownColumnWithUnsafeNameDoesNotExposePathOrControlCharacters()
    {
        var columns = new[] { string.Join('\\', "C:", "private", "member"), "future\ncolumn" };
        foreach (var column in columns)
        {
            var bytes = await WriteUnknownColumnAsync(column, "string");

            var error = await Assert.ThrowsAsync<ArgumentException>(() => new MemberStore().ReadAsync(bytes));

            Assert.Equal("member_store: unsupported member column '<invalid column name>'", error.Message);
            Assert.DoesNotContain("VERY_SENSITIVE_MEMBER_VALUE", error.Message);
            Assert.DoesNotContain("ADJACENT_MEMBER_VALUE", error.Message);
        }
    }

    [Fact]
    public async Task UnknownNestedColumnIsRejectedEvenWhenItsLeafNameIsKnown()
    {
        var name = new DataField<string>("name");
        var leaf = new DataField<string>("status");
        var nested = new StructField("future_struct", leaf);
        using var output = new MemoryStream();
        await using (var writer = await ParquetWriter.CreateAsync(new ParquetSchema(name, nested), output))
        {
            using var group = writer.CreateRowGroup();
            await group.WriteAsync(name, new[] { "ADJACENT_MEMBER_VALUE" });
            await group.WriteAsync(leaf, new[] { "VERY_SENSITIVE_MEMBER_VALUE" });
        }

        var error = await Assert.ThrowsAsync<ArgumentException>(() => new MemberStore().ReadAsync(output.ToArray()));

        Assert.Equal("member_store: unsupported member column 'future_struct'", error.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_MEMBER_VALUE", error.ToString());
    }

    [Fact]
    public async Task ReadRejectsFileWithoutRecognizedMemberColumns()
    {
        var unknownField = new DataField<string>("future_column");
        var schema = new ParquetSchema(unknownField);
        var bytes = await WriteParquetAsync(
            schema,
            (unknownField, ["Ignored"]));

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => new MemberStore().ReadAsync(bytes));

        Assert.Equal("member_store: unsupported member column 'future_column'", exception.Message);
    }

    private static async Task<byte[]> WriteParquetAsync(
        ParquetSchema schema,
        params (DataField<string> Field, string[] Values)[] columns)
    {
        using var output = new MemoryStream();
        await using (var writer = await ParquetWriter.CreateAsync(schema, output))
        {
            using var rowGroup = writer.CreateRowGroup();
            foreach (var (field, values) in columns)
            {
                await rowGroup.WriteAsync(field, values);
            }
        }

        return output.ToArray();
    }

    private static async Task<byte[]> WriteUnknownColumnAsync(string name, string kind)
    {
        var known = new DataField<string>("name");
        DataField unknown = kind switch
        {
            "numeric" => new DataField<long>(name),
            "binary" => new DataField<byte[]>(name),
            _ => new DataField<string>(name, nullable: kind == "nullable")
        };
        using var output = new MemoryStream();
        await using (var writer = await ParquetWriter.CreateAsync(new ParquetSchema(known, unknown), output))
        {
            using var group = writer.CreateRowGroup();
            await group.WriteAsync(known, kind == "nullable"
                ? new[] { "ADJACENT_MEMBER_VALUE", "ADJACENT_MEMBER_VALUE" }
                : new[] { "ADJACENT_MEMBER_VALUE" });
            if (kind == "numeric")
                await group.WriteAsync<long>(unknown, new long[] { 42 }.AsMemory());
            else if (kind == "binary")
                await group.WriteAsync(unknown, new[] { System.Text.Encoding.UTF8.GetBytes("VERY_SENSITIVE_MEMBER_VALUE") });
            else
                await group.WriteAsync(unknown, kind == "nullable"
                    ? new string?[] { "VERY_SENSITIVE_MEMBER_VALUE", null }
                    : new string?[] { "VERY_SENSITIVE_MEMBER_VALUE" });
        }

        return output.ToArray();
    }
}
