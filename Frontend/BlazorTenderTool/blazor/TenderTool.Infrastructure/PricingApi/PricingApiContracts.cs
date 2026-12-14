#nullable enable

using System.Text.Json;
using System.Text.Json.Serialization;
using TenderTool.Application.Schemes;
using TenderTool.Application.Schemes.Import;

namespace TenderTool.Infrastructure.PricingApi;

public sealed record ProductInfo(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("rating_type")] string RatingType,
    [property: JsonPropertyName("member_source")] string MemberSource,
    [property: JsonPropertyName("cover_column")] string CoverColumn);

public sealed record ProductsResponse(
    [property: JsonPropertyName("products")] IReadOnlyList<ProductInfo> Products);

public sealed record SnapshotInfo(
    [property: JsonPropertyName("versions")] IReadOnlyList<string> Versions,
    [property: JsonPropertyName("default")] string? Default);

public sealed record SnapshotsResponse(
    [property: JsonPropertyName("basis")] SnapshotInfo Basis,
    [property: JsonPropertyName("assumptions")] SnapshotInfo Assumptions);

public sealed record ValidateRequest(
    [property: JsonPropertyName("input_name")] string? InputName = null,
    [property: JsonPropertyName("upload_id")] string? UploadId = null,
    [property: JsonPropertyName("basis_version")] string? BasisVersion = null,
    [property: JsonPropertyName("assumption_version")] string? AssumptionVersion = null);

public sealed record ValidateResponse(
    [property: JsonPropertyName("valid")] bool Valid,
    [property: JsonPropertyName("input_name")] string InputName,
    [property: JsonPropertyName("active_products")] IReadOnlyList<string> ActiveProducts,
    [property: JsonPropertyName("warnings")] IReadOnlyList<string> Warnings,
    [property: JsonPropertyName("errors")] IReadOnlyList<string> Errors,
    [property: JsonPropertyName("basis_version")] string BasisVersion,
    [property: JsonPropertyName("assumption_version")] string AssumptionVersion);

public sealed record UploadResponse(
    [property: JsonPropertyName("upload_id")] string UploadId,
    [property: JsonPropertyName("input_name")] string InputName,
    [property: JsonPropertyName("size_bytes")] long SizeBytes);

public sealed record JobRequest(
    [property: JsonPropertyName("kind")] string Kind = "pricing",
    [property: JsonPropertyName("input_name")] string? InputName = null,
    [property: JsonPropertyName("upload_id")] string? UploadId = null,
    [property: JsonPropertyName("basis_version")] string? BasisVersion = null,
    [property: JsonPropertyName("assumption_version")] string? AssumptionVersion = null,
    [property: JsonPropertyName("idempotency_key")] string? IdempotencyKey = null);

public sealed record JobError(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);

public sealed record JobSubmitted(
    [property: JsonPropertyName("job_id")] string JobId,
    [property: JsonPropertyName("status")] string Status);

public sealed record JobStatus(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("phase")] string? Phase,
    [property: JsonPropertyName("result_id")] string? ResultId,
    [property: JsonPropertyName("error")] JobError? Error);

public sealed record ProductSummaryRow(
    [property: JsonPropertyName("product")] string Product,
    [property: JsonPropertyName("members")] int Members,
    [property: JsonPropertyName("covered_members")] int CoveredMembers,
    [property: JsonPropertyName("total_annual_premium")] double TotalAnnualPremium,
    [property: JsonPropertyName("total_cover")] double TotalCover,
    [property: JsonPropertyName("average_premium")] double AveragePremium);

public sealed record QuoteSummary(
    [property: JsonPropertyName("result_id")] string ResultId,
    [property: JsonPropertyName("scheme_name")] string SchemeName,
    [property: JsonPropertyName("quote_number")] string QuoteNumber,
    [property: JsonPropertyName("calculation_date")] string CalculationDate,
    [property: JsonPropertyName("active_products")] IReadOnlyList<string> ActiveProducts,
    [property: JsonPropertyName("aggregates")] IReadOnlyDictionary<string, double> Aggregates,
    [property: JsonPropertyName("warnings")] IReadOnlyList<string> Warnings,
    [property: JsonPropertyName("timings")] IReadOnlyDictionary<string, double> Timings,
    [property: JsonPropertyName("basis_version")] string BasisVersion,
    [property: JsonPropertyName("assumption_version")] string AssumptionVersion,
    [property: JsonPropertyName("products")] IReadOnlyList<ProductSummaryRow> Products);

public sealed record MembersPage(
    [property: JsonPropertyName("result_id")] string ResultId,
    [property: JsonPropertyName("product")] string Product,
    [property: JsonPropertyName("offset")] int Offset,
    [property: JsonPropertyName("limit")] int Limit,
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("columns")] IReadOnlyList<string> Columns,
    [property: JsonPropertyName("rows")] IReadOnlyList<Dictionary<string, JsonElement>> Rows);

public sealed record ReadyResponse(
    [property: JsonPropertyName("ready")] bool Ready);

public sealed record AutosaveSaveRequest(
    [property: JsonPropertyName("workspace_id")] Guid WorkspaceId,
    [property: JsonPropertyName("expected_version")] long? ExpectedVersion,
    [property: JsonPropertyName("snapshot_base64")] string SnapshotBase64);

public sealed record AutosaveReleaseRequest(
    [property: JsonPropertyName("version")] long Version);

public sealed record AutosaveMetadataResponse(
    [property: JsonPropertyName("workspace_id")] Guid WorkspaceId,
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("saved_at")] DateTimeOffset SavedAt);

public sealed record AutosaveSnapshotResponse(
    [property: JsonPropertyName("workspace_id")] Guid WorkspaceId,
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("saved_at")] DateTimeOffset SavedAt,
    [property: JsonPropertyName("snapshot_base64")] string SnapshotBase64);

public sealed record AutosaveListResponse(
    [property: JsonPropertyName("autosaves")] IReadOnlyList<AutosaveMetadataResponse> Autosaves);

public sealed record LegacyAutosaveImportRequest(
    [property: JsonPropertyName("workspace_id")] Guid WorkspaceId,
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("saved_at_ticks")] long SavedAtTicks,
    [property: JsonPropertyName("lease_until_ticks")] long LeaseUntilTicks,
    [property: JsonPropertyName("snapshot_base64")] string SnapshotBase64);

public sealed record LegacyAutosaveImportResponse(
    [property: JsonPropertyName("imported")] bool Imported);

public sealed record AutosaveMigrationResponse(
    [property: JsonPropertyName("completed")] bool Completed);

public sealed record SchemeReferenceOptionResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("list")]
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    SchemeReferenceList List,
    [property: JsonPropertyName("value")] string Value,
    [property: JsonPropertyName("display_order")] int DisplayOrder,
    [property: JsonPropertyName("is_active")] bool IsActive,
    [property: JsonPropertyName("concurrency_token")] string ConcurrencyToken);

public sealed record SchemeReferenceVersionResponse(
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("published_at")] DateTimeOffset PublishedAt,
    [property: JsonPropertyName("published_by")] string PublishedBy,
    [property: JsonPropertyName("change_reason")] string? ChangeReason);

public sealed record SchemeReferenceOptionsResponse(
    [property: JsonPropertyName("quote_types")] IReadOnlyList<SchemeReferenceOptionResponse> QuoteTypes,
    [property: JsonPropertyName("quote_groups")] IReadOnlyList<SchemeReferenceOptionResponse> QuoteGroups,
    [property: JsonPropertyName("quote_numbers")] IReadOnlyList<int> QuoteNumbers,
    [property: JsonPropertyName("intermediaries")] IReadOnlyList<SchemeReferenceOptionResponse> Intermediaries,
    [property: JsonPropertyName("branches")] IReadOnlyList<SchemeReferenceOptionResponse> Branches,
    [property: JsonPropertyName("commission_scales")] IReadOnlyList<SchemeReferenceOptionResponse> CommissionScales,
    [property: JsonPropertyName("premium_frequencies")] IReadOnlyList<SchemeReferenceOptionResponse> PremiumFrequencies,
    [property: JsonPropertyName("fee_structures")] IReadOnlyList<SchemeReferenceOptionResponse> FeeStructures,
    [property: JsonPropertyName("industries")] IReadOnlyList<SchemeReferenceOptionResponse> Industries,
    [property: JsonPropertyName("regions")] IReadOnlyList<SchemeReferenceOptionResponse> Regions,
    [property: JsonPropertyName("salary_definitions")] IReadOnlyList<SchemeReferenceOptionResponse> SalaryDefinitions,
    [property: JsonPropertyName("effective_data_minimum_date")] DateOnly EffectiveDataMinimumDate,
    [property: JsonPropertyName("calculation_minimum_date")] DateOnly CalculationMinimumDate,
    [property: JsonPropertyName("commencement_minimum_date")] DateOnly CommencementMinimumDate,
    [property: JsonPropertyName("version")] SchemeReferenceVersionResponse Version);

public sealed record SchemeCommissionBandResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("commission_scale")] string CommissionScale,
    [property: JsonPropertyName("intermediary")] string Intermediary,
    [property: JsonPropertyName("band_number")] int BandNumber,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    [property: JsonPropertyName("rate")] decimal Rate,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    [property: JsonPropertyName("threshold")] decimal? Threshold,
    [property: JsonPropertyName("is_active")] bool IsActive,
    [property: JsonPropertyName("concurrency_token")] string ConcurrencyToken);

public sealed record SchemeReferenceImportRequest(
    [property: JsonPropertyName("snapshot")] ValidatedSchemeReferenceSnapshot Snapshot,
    [property: JsonPropertyName("source_checksum")] string SourceChecksum,
    [property: JsonPropertyName("actor_id")] string ActorId,
    [property: JsonPropertyName("change_reason")] string ChangeReason);

public sealed record SchemeReferenceImportResponse(
    [property: JsonPropertyName("outcome")] string Outcome,
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("source_checksum")] string SourceChecksum);

internal sealed record ApiErrorEnvelope(
    [property: JsonPropertyName("error")] ApiErrorBody? Error);

internal sealed record ApiErrorBody(
    [property: JsonPropertyName("code")] string? Code,
    [property: JsonPropertyName("message")] string? Message);
