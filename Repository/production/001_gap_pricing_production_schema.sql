/*
GAP Pricing Engine - Production Schema v1
Author/workstream: Mohamed Hussein Gadiwala
Target: Microsoft SQL Server 2019+
Design: versioned quote configuration, batch execution, immutable object lineage,
        member-level and aggregate results, append-only status history.

Deployment notes
1. Run in the target database. This script intentionally contains no USE statement.
2. Objects are created in the [pricing] schema to coexist with the legacy dbo PoC.
3. Run first in a disposable/test database and validate before promotion.
4. This is an idempotent baseline creator, not a destructive legacy migration.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'pricing')
    EXEC(N'CREATE SCHEMA [pricing] AUTHORIZATION [dbo];');
GO

/* ---------- Reference data ---------- */
IF OBJECT_ID(N'pricing.product_family', N'U') IS NULL
CREATE TABLE pricing.product_family (
    product_family_id smallint IDENTITY(1,1) NOT NULL CONSTRAINT PK_product_family PRIMARY KEY,
    code nvarchar(30) NOT NULL CONSTRAINT UQ_product_family_code UNIQUE,
    display_name nvarchar(100) NOT NULL,
    is_active bit NOT NULL CONSTRAINT DF_product_family_active DEFAULT (1),
    created_at datetime2(7) NOT NULL CONSTRAINT DF_product_family_created DEFAULT SYSUTCDATETIME()
);
GO

IF OBJECT_ID(N'pricing.product', N'U') IS NULL
CREATE TABLE pricing.product (
    product_id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_product PRIMARY KEY,
    code nvarchar(30) NOT NULL CONSTRAINT UQ_product_code UNIQUE,
    display_name nvarchar(100) NOT NULL,
    product_family_id smallint NOT NULL,
    engine_product_code nvarchar(50) NOT NULL,
    requires_product_id int NULL,
    sort_order smallint NOT NULL CONSTRAINT DF_product_sort DEFAULT (0),
    is_active bit NOT NULL CONSTRAINT DF_product_active DEFAULT (1),
    created_at datetime2(7) NOT NULL CONSTRAINT DF_product_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_product_family FOREIGN KEY (product_family_id) REFERENCES pricing.product_family(product_family_id),
    CONSTRAINT FK_product_requires FOREIGN KEY (requires_product_id) REFERENCES pricing.product(product_id)
);
GO

IF OBJECT_ID(N'pricing.product_variant', N'U') IS NULL
CREATE TABLE pricing.product_variant (
    product_variant_id smallint IDENTITY(1,1) NOT NULL CONSTRAINT PK_product_variant PRIMARY KEY,
    code nvarchar(30) NOT NULL CONSTRAINT UQ_product_variant_code UNIQUE,
    display_name nvarchar(100) NOT NULL,
    is_active bit NOT NULL CONSTRAINT DF_product_variant_active DEFAULT (1)
);
GO

IF OBJECT_ID(N'pricing.status_code', N'U') IS NULL
CREATE TABLE pricing.status_code (
    status_code nvarchar(30) NOT NULL CONSTRAINT PK_status_code PRIMARY KEY,
    display_name nvarchar(100) NOT NULL,
    is_terminal bit NOT NULL CONSTRAINT DF_status_terminal DEFAULT (0),
    is_success bit NOT NULL CONSTRAINT DF_status_success DEFAULT (0),
    sort_order smallint NOT NULL CONSTRAINT DF_status_sort DEFAULT (0),
    is_active bit NOT NULL CONSTRAINT DF_status_active DEFAULT (1)
);
GO

IF OBJECT_ID(N'pricing.error_code', N'U') IS NULL
CREATE TABLE pricing.error_code (
    error_code nvarchar(50) NOT NULL CONSTRAINT PK_error_code PRIMARY KEY,
    display_name nvarchar(200) NOT NULL,
    severity nvarchar(20) NOT NULL CONSTRAINT DF_error_severity DEFAULT (N'ERROR'),
    is_retryable bit NOT NULL CONSTRAINT DF_error_retryable DEFAULT (0),
    is_active bit NOT NULL CONSTRAINT DF_error_active DEFAULT (1),
    CONSTRAINT CK_error_severity CHECK (severity IN (N'INFO',N'WARNING',N'ERROR',N'CRITICAL'))
);
GO

IF OBJECT_ID(N'pricing.code_set', N'U') IS NULL
CREATE TABLE pricing.code_set (
    code_set_name nvarchar(50) NOT NULL,
    code nvarchar(50) NOT NULL,
    display_name nvarchar(150) NOT NULL,
    sort_order smallint NOT NULL CONSTRAINT DF_code_set_sort DEFAULT (0),
    is_active bit NOT NULL CONSTRAINT DF_code_set_active DEFAULT (1),
    metadata_json nvarchar(max) NULL,
    CONSTRAINT PK_code_set PRIMARY KEY (code_set_name, code),
    CONSTRAINT CK_code_set_json CHECK (metadata_json IS NULL OR ISJSON(metadata_json) = 1)
);
GO

IF OBJECT_ID(N'pricing.staff', N'U') IS NULL
CREATE TABLE pricing.staff (
    staff_id uniqueidentifier NOT NULL CONSTRAINT DF_staff_id DEFAULT NEWSEQUENTIALID(),
    full_name nvarchar(200) NOT NULL,
    email nvarchar(320) NOT NULL,
    is_active bit NOT NULL CONSTRAINT DF_staff_active DEFAULT (1),
    created_at datetime2(7) NOT NULL CONSTRAINT DF_staff_created DEFAULT SYSUTCDATETIME(),
    updated_at datetime2(7) NULL,
    row_version rowversion NOT NULL,
    CONSTRAINT PK_staff PRIMARY KEY CLUSTERED (staff_id),
    CONSTRAINT UQ_staff_email UNIQUE (email)
);
GO

/* ---------- Business structure ---------- */
IF OBJECT_ID(N'pricing.case_', N'U') IS NULL
CREATE TABLE pricing.case_ (
    case_id uniqueidentifier NOT NULL CONSTRAINT DF_case_id DEFAULT NEWSEQUENTIALID(),
    chorus_quote_number nvarchar(30) NULL,
    chorus_gapq nvarchar(30) NULL,
    tender_number nvarchar(50) NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_case_created DEFAULT SYSUTCDATETIME(),
    created_by uniqueidentifier NULL,
    CONSTRAINT PK_case PRIMARY KEY CLUSTERED (case_id),
    CONSTRAINT FK_case_created_by FOREIGN KEY (created_by) REFERENCES pricing.staff(staff_id)
);
GO

IF OBJECT_ID(N'pricing.scheme', N'U') IS NULL
CREATE TABLE pricing.scheme (
    scheme_id uniqueidentifier NOT NULL CONSTRAINT DF_scheme_id DEFAULT NEWSEQUENTIALID(),
    case_id uniqueidentifier NULL,
    scheme_business_key nvarchar(200) NOT NULL,
    scheme_name nvarchar(200) NOT NULL,
    client_status_code nvarchar(50) NULL,
    broker_code nvarchar(50) NULL,
    branch_code nvarchar(50) NULL,
    client_manager_staff_id uniqueidentifier NULL,
    industry_code nvarchar(50) NULL,
    region_json nvarchar(max) NULL,
    is_active bit NOT NULL CONSTRAINT DF_scheme_active DEFAULT (1),
    created_at datetime2(7) NOT NULL CONSTRAINT DF_scheme_created DEFAULT SYSUTCDATETIME(),
    updated_at datetime2(7) NULL,
    created_by uniqueidentifier NULL,
    updated_by uniqueidentifier NULL,
    row_version rowversion NOT NULL,
    CONSTRAINT PK_scheme PRIMARY KEY CLUSTERED (scheme_id),
    CONSTRAINT UQ_scheme_business_key UNIQUE (scheme_business_key),
    CONSTRAINT FK_scheme_case FOREIGN KEY (case_id) REFERENCES pricing.case_(case_id),
    CONSTRAINT FK_scheme_manager FOREIGN KEY (client_manager_staff_id) REFERENCES pricing.staff(staff_id),
    CONSTRAINT FK_scheme_created_by FOREIGN KEY (created_by) REFERENCES pricing.staff(staff_id),
    CONSTRAINT FK_scheme_updated_by FOREIGN KEY (updated_by) REFERENCES pricing.staff(staff_id),
    CONSTRAINT CK_scheme_region_json CHECK (region_json IS NULL OR ISJSON(region_json) = 1)
);
GO

/* ---------- Quote management ---------- */
IF OBJECT_ID(N'pricing.quote', N'U') IS NULL
CREATE TABLE pricing.quote (
    quote_id uniqueidentifier NOT NULL CONSTRAINT DF_quote_id DEFAULT NEWSEQUENTIALID(),
    scheme_id uniqueidentifier NOT NULL,
    quote_sequence int NOT NULL,
    external_quote_number nvarchar(50) NULL,
    quote_type_code nvarchar(50) NOT NULL,
    quote_group_code nvarchar(50) NOT NULL,
    is_active bit NOT NULL CONSTRAINT DF_quote_active DEFAULT (1),
    created_at datetime2(7) NOT NULL CONSTRAINT DF_quote_created DEFAULT SYSUTCDATETIME(),
    created_by uniqueidentifier NULL,
    CONSTRAINT PK_quote PRIMARY KEY CLUSTERED (quote_id),
    CONSTRAINT UQ_quote_sequence UNIQUE (scheme_id, quote_sequence),
    CONSTRAINT FK_quote_scheme FOREIGN KEY (scheme_id) REFERENCES pricing.scheme(scheme_id),
    CONSTRAINT FK_quote_created_by FOREIGN KEY (created_by) REFERENCES pricing.staff(staff_id),
    CONSTRAINT CK_quote_sequence CHECK (quote_sequence >= 1)
);
GO

IF OBJECT_ID(N'pricing.quote_version', N'U') IS NULL
CREATE TABLE pricing.quote_version (
    quote_version_id uniqueidentifier NOT NULL CONSTRAINT DF_quote_version_id DEFAULT NEWSEQUENTIALID(),
    quote_id uniqueidentifier NOT NULL,
    version_number int NOT NULL,
    calculation_date date NOT NULL,
    commencement_date date NULL,
    quote_context_code nvarchar(50) NOT NULL,
    allocator_staff_id uniqueidentifier NULL,
    doer_staff_id uniqueidentifier NULL,
    checker_staff_id uniqueidentifier NULL,
    status_code nvarchar(30) NOT NULL,
    config_schema_version nvarchar(30) NOT NULL,
    config_hash char(64) NOT NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_quote_version_created DEFAULT SYSUTCDATETIME(),
    created_by uniqueidentifier NULL,
    CONSTRAINT PK_quote_version PRIMARY KEY CLUSTERED (quote_version_id),
    CONSTRAINT UQ_quote_version UNIQUE (quote_id, version_number),
    CONSTRAINT FK_quote_version_quote FOREIGN KEY (quote_id) REFERENCES pricing.quote(quote_id),
    CONSTRAINT FK_quote_version_status FOREIGN KEY (status_code) REFERENCES pricing.status_code(status_code),
    CONSTRAINT FK_quote_version_allocator FOREIGN KEY (allocator_staff_id) REFERENCES pricing.staff(staff_id),
    CONSTRAINT FK_quote_version_doer FOREIGN KEY (doer_staff_id) REFERENCES pricing.staff(staff_id),
    CONSTRAINT FK_quote_version_checker FOREIGN KEY (checker_staff_id) REFERENCES pricing.staff(staff_id),
    CONSTRAINT FK_quote_version_created_by FOREIGN KEY (created_by) REFERENCES pricing.staff(staff_id),
    CONSTRAINT CK_quote_version_number CHECK (version_number >= 1),
    CONSTRAINT CK_quote_version_hash CHECK (config_hash NOT LIKE '%[^0-9A-Fa-f]%' AND LEN(config_hash) = 64)
);
GO

IF OBJECT_ID(N'pricing.quote_product', N'U') IS NULL
CREATE TABLE pricing.quote_product (
    quote_product_id uniqueidentifier NOT NULL CONSTRAINT DF_quote_product_id DEFAULT NEWSEQUENTIALID(),
    quote_version_id uniqueidentifier NOT NULL,
    product_id int NOT NULL,
    product_variant_id smallint NULL,
    is_priced bit NOT NULL CONSTRAINT DF_quote_product_priced DEFAULT (1),
    experience_rated bit NOT NULL CONSTRAINT DF_quote_product_exp DEFAULT (0),
    expressed_over_gla bit NULL,
    policy_code nvarchar(50) NULL,
    rating_code nvarchar(50) NULL,
    config_json nvarchar(max) NOT NULL CONSTRAINT DF_quote_product_json DEFAULT (N'{}'),
    config_schema_version nvarchar(30) NOT NULL,
    config_hash char(64) NOT NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_quote_product_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_quote_product PRIMARY KEY CLUSTERED (quote_product_id),
    CONSTRAINT UQ_quote_product UNIQUE (quote_version_id, product_id, product_variant_id),
    CONSTRAINT FK_quote_product_version FOREIGN KEY (quote_version_id) REFERENCES pricing.quote_version(quote_version_id),
    CONSTRAINT FK_quote_product_product FOREIGN KEY (product_id) REFERENCES pricing.product(product_id),
    CONSTRAINT FK_quote_product_variant FOREIGN KEY (product_variant_id) REFERENCES pricing.product_variant(product_variant_id),
    CONSTRAINT CK_quote_product_json CHECK (ISJSON(config_json) = 1),
    CONSTRAINT CK_quote_product_hash CHECK (config_hash NOT LIKE '%[^0-9A-Fa-f]%' AND LEN(config_hash) = 64)
);
GO

IF OBJECT_ID(N'pricing.scheme_category', N'U') IS NULL
CREATE TABLE pricing.scheme_category (
    scheme_category_id uniqueidentifier NOT NULL CONSTRAINT DF_scheme_category_id DEFAULT NEWSEQUENTIALID(),
    quote_version_id uniqueidentifier NOT NULL,
    category_number int NOT NULL,
    category_name nvarchar(200) NOT NULL,
    category_flag nvarchar(50) NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_scheme_category_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_scheme_category PRIMARY KEY CLUSTERED (scheme_category_id),
    CONSTRAINT UQ_scheme_category UNIQUE (quote_version_id, category_number),
    CONSTRAINT FK_scheme_category_version FOREIGN KEY (quote_version_id) REFERENCES pricing.quote_version(quote_version_id),
    CONSTRAINT CK_scheme_category_number CHECK (category_number >= 1)
);
GO

IF OBJECT_ID(N'pricing.category_config', N'U') IS NULL
CREATE TABLE pricing.category_config (
    category_config_id uniqueidentifier NOT NULL CONSTRAINT DF_category_config_id DEFAULT NEWSEQUENTIALID(),
    quote_product_id uniqueidentifier NOT NULL,
    scheme_category_id uniqueidentifier NOT NULL,
    member_type_code nvarchar(50) NULL,
    benefit_type_code nvarchar(50) NULL,
    config_json nvarchar(max) NOT NULL,
    config_schema_version nvarchar(30) NOT NULL,
    config_hash char(64) NOT NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_category_config_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_category_config PRIMARY KEY CLUSTERED (category_config_id),
    CONSTRAINT UQ_category_config UNIQUE (quote_product_id, scheme_category_id),
    CONSTRAINT FK_category_config_product FOREIGN KEY (quote_product_id) REFERENCES pricing.quote_product(quote_product_id),
    CONSTRAINT FK_category_config_category FOREIGN KEY (scheme_category_id) REFERENCES pricing.scheme_category(scheme_category_id),
    CONSTRAINT CK_category_config_json CHECK (ISJSON(config_json) = 1),
    CONSTRAINT CK_category_config_hash CHECK (config_hash NOT LIKE '%[^0-9A-Fa-f]%' AND LEN(config_hash) = 64)
);
GO

/* ---------- Immutable object registry ---------- */
IF OBJECT_ID(N'pricing.stored_object', N'U') IS NULL
CREATE TABLE pricing.stored_object (
    object_id uniqueidentifier NOT NULL CONSTRAINT DF_stored_object_id DEFAULT NEWSEQUENTIALID(),
    bucket nvarchar(255) NOT NULL,
    object_key nvarchar(1024) NOT NULL,
    version_id nvarchar(255) NOT NULL,
    object_locator_hash binary(32) NOT NULL,
    zone nvarchar(30) NOT NULL,
    object_type_code nvarchar(50) NOT NULL,
    content_type nvarchar(255) NULL,
    size_bytes bigint NOT NULL,
    sha256 char(64) NOT NULL,
    original_name nvarchar(260) NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_stored_object_created DEFAULT SYSUTCDATETIME(),
    created_by uniqueidentifier NULL,
    deleted_at datetime2(7) NULL,
    CONSTRAINT PK_stored_object PRIMARY KEY CLUSTERED (object_id),
    CONSTRAINT UQ_stored_object_locator_hash UNIQUE (object_locator_hash),
    CONSTRAINT FK_stored_object_created_by FOREIGN KEY (created_by) REFERENCES pricing.staff(staff_id),
    CONSTRAINT CK_stored_object_zone CHECK (zone IN (N'LANDING',N'QUARANTINE',N'REFERENCE',N'INPUT',N'RUN',N'OUTPUT')),
    CONSTRAINT CK_stored_object_size CHECK (size_bytes >= 0),
    CONSTRAINT CK_stored_object_hash CHECK (sha256 NOT LIKE '%[^0-9A-Fa-f]%' AND LEN(sha256) = 64)
);
GO

IF OBJECT_ID(N'pricing.quote_input', N'U') IS NULL
CREATE TABLE pricing.quote_input (
    quote_input_id uniqueidentifier NOT NULL CONSTRAINT DF_quote_input_id DEFAULT NEWSEQUENTIALID(),
    quote_version_id uniqueidentifier NOT NULL,
    quote_product_id uniqueidentifier NULL,
    input_number int NOT NULL,
    input_role_code nvarchar(50) NOT NULL,
    input_type_code nvarchar(50) NOT NULL,
    input_source_code nvarchar(50) NOT NULL,
    object_id uniqueidentifier NOT NULL,
    schema_version nvarchar(30) NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_quote_input_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_quote_input PRIMARY KEY CLUSTERED (quote_input_id),
    CONSTRAINT UQ_quote_input_number UNIQUE (quote_version_id, input_number),
    CONSTRAINT FK_quote_input_version FOREIGN KEY (quote_version_id) REFERENCES pricing.quote_version(quote_version_id),
    CONSTRAINT FK_quote_input_product FOREIGN KEY (quote_product_id) REFERENCES pricing.quote_product(quote_product_id),
    CONSTRAINT FK_quote_input_object FOREIGN KEY (object_id) REFERENCES pricing.stored_object(object_id),
    CONSTRAINT CK_quote_input_number CHECK (input_number >= 1)
);
GO

/* ---------- Execution and versioning ---------- */
IF OBJECT_ID(N'pricing.engine_version', N'U') IS NULL
CREATE TABLE pricing.engine_version (
    engine_version_id uniqueidentifier NOT NULL CONSTRAINT DF_engine_version_id DEFAULT NEWSEQUENTIALID(),
    version_code nvarchar(50) NOT NULL,
    image_tag nvarchar(200) NULL,
    git_commit_hash char(40) NOT NULL,
    dependency_lock_hash char(64) NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_engine_version_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_engine_version PRIMARY KEY CLUSTERED (engine_version_id),
    CONSTRAINT UQ_engine_version UNIQUE (git_commit_hash, image_tag)
);
GO

IF OBJECT_ID(N'pricing.basis_version', N'U') IS NULL
CREATE TABLE pricing.basis_version (
    basis_version_id uniqueidentifier NOT NULL CONSTRAINT DF_basis_version_id DEFAULT NEWSEQUENTIALID(),
    version_code nvarchar(50) NOT NULL CONSTRAINT UQ_basis_version_code UNIQUE,
    manifest_object_id uniqueidentifier NOT NULL,
    bundle_hash char(64) NOT NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_basis_version_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_basis_version PRIMARY KEY CLUSTERED (basis_version_id),
    CONSTRAINT FK_basis_manifest FOREIGN KEY (manifest_object_id) REFERENCES pricing.stored_object(object_id),
    CONSTRAINT CK_basis_hash CHECK (bundle_hash NOT LIKE '%[^0-9A-Fa-f]%' AND LEN(bundle_hash) = 64)
);
GO

IF OBJECT_ID(N'pricing.assumption_version', N'U') IS NULL
CREATE TABLE pricing.assumption_version (
    assumption_version_id uniqueidentifier NOT NULL CONSTRAINT DF_assumption_version_id DEFAULT NEWSEQUENTIALID(),
    version_code nvarchar(50) NOT NULL CONSTRAINT UQ_assumption_version_code UNIQUE,
    manifest_object_id uniqueidentifier NOT NULL,
    bundle_hash char(64) NOT NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_assumption_version_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_assumption_version PRIMARY KEY CLUSTERED (assumption_version_id),
    CONSTRAINT FK_assumption_manifest FOREIGN KEY (manifest_object_id) REFERENCES pricing.stored_object(object_id),
    CONSTRAINT CK_assumption_hash CHECK (bundle_hash NOT LIKE '%[^0-9A-Fa-f]%' AND LEN(bundle_hash) = 64)
);
GO

IF OBJECT_ID(N'pricing.run', N'U') IS NULL
CREATE TABLE pricing.run (
    run_id uniqueidentifier NOT NULL CONSTRAINT DF_run_id DEFAULT NEWSEQUENTIALID(),
    engine_version_id uniqueidentifier NOT NULL,
    basis_version_id uniqueidentifier NOT NULL,
    assumption_version_id uniqueidentifier NOT NULL,
    workbench_version nvarchar(50) NULL,
    correlation_id uniqueidentifier NOT NULL,
    status_code nvarchar(30) NOT NULL,
    requested_by uniqueidentifier NULL,
    started_at datetime2(7) NULL,
    completed_at datetime2(7) NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_run_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_run PRIMARY KEY CLUSTERED (run_id),
    CONSTRAINT UQ_run_correlation UNIQUE (correlation_id),
    CONSTRAINT FK_run_engine FOREIGN KEY (engine_version_id) REFERENCES pricing.engine_version(engine_version_id),
    CONSTRAINT FK_run_basis FOREIGN KEY (basis_version_id) REFERENCES pricing.basis_version(basis_version_id),
    CONSTRAINT FK_run_assumption FOREIGN KEY (assumption_version_id) REFERENCES pricing.assumption_version(assumption_version_id),
    CONSTRAINT FK_run_status FOREIGN KEY (status_code) REFERENCES pricing.status_code(status_code),
    CONSTRAINT FK_run_requester FOREIGN KEY (requested_by) REFERENCES pricing.staff(staff_id),
    CONSTRAINT CK_run_dates CHECK (completed_at IS NULL OR started_at IS NULL OR completed_at >= started_at)
);
GO

IF OBJECT_ID(N'pricing.run_quote', N'U') IS NULL
CREATE TABLE pricing.run_quote (
    run_quote_id uniqueidentifier NOT NULL CONSTRAINT DF_run_quote_id DEFAULT NEWSEQUENTIALID(),
    run_id uniqueidentifier NOT NULL,
    quote_version_id uniqueidentifier NOT NULL,
    batch_slot tinyint NOT NULL,
    attempt_number int NOT NULL CONSTRAINT DF_run_quote_attempt DEFAULT (1),
    status_code nvarchar(30) NOT NULL,
    error_code nvarchar(50) NULL,
    error_summary nvarchar(2000) NULL,
    started_at datetime2(7) NULL,
    completed_at datetime2(7) NULL,
    CONSTRAINT PK_run_quote PRIMARY KEY CLUSTERED (run_quote_id),
    CONSTRAINT UQ_run_quote_slot UNIQUE (run_id, batch_slot),
    CONSTRAINT UQ_run_quote_attempt UNIQUE (run_id, quote_version_id, attempt_number),
    CONSTRAINT FK_run_quote_run FOREIGN KEY (run_id) REFERENCES pricing.run(run_id),
    CONSTRAINT FK_run_quote_version FOREIGN KEY (quote_version_id) REFERENCES pricing.quote_version(quote_version_id),
    CONSTRAINT FK_run_quote_status FOREIGN KEY (status_code) REFERENCES pricing.status_code(status_code),
    CONSTRAINT FK_run_quote_error FOREIGN KEY (error_code) REFERENCES pricing.error_code(error_code),
    CONSTRAINT CK_run_quote_slot CHECK (batch_slot BETWEEN 1 AND 6),
    CONSTRAINT CK_run_quote_attempt CHECK (attempt_number >= 1),
    CONSTRAINT CK_run_quote_dates CHECK (completed_at IS NULL OR started_at IS NULL OR completed_at >= started_at)
);
GO

IF OBJECT_ID(N'pricing.run_status_event', N'U') IS NULL
CREATE TABLE pricing.run_status_event (
    run_status_event_id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_run_status_event PRIMARY KEY CLUSTERED,
    run_id uniqueidentifier NOT NULL,
    run_quote_id uniqueidentifier NULL,
    status_code nvarchar(30) NOT NULL,
    error_code nvarchar(50) NULL,
    error_json nvarchar(max) NULL,
    occurred_at datetime2(7) NOT NULL CONSTRAINT DF_run_status_occurred DEFAULT SYSUTCDATETIME(),
    sequence_number int NOT NULL,
    created_by uniqueidentifier NULL,
    CONSTRAINT UQ_run_status_sequence UNIQUE (run_id, sequence_number),
    CONSTRAINT FK_run_status_run FOREIGN KEY (run_id) REFERENCES pricing.run(run_id),
    CONSTRAINT FK_run_status_quote FOREIGN KEY (run_quote_id) REFERENCES pricing.run_quote(run_quote_id),
    CONSTRAINT FK_run_status_code FOREIGN KEY (status_code) REFERENCES pricing.status_code(status_code),
    CONSTRAINT FK_run_status_error FOREIGN KEY (error_code) REFERENCES pricing.error_code(error_code),
    CONSTRAINT FK_run_status_creator FOREIGN KEY (created_by) REFERENCES pricing.staff(staff_id),
    CONSTRAINT CK_run_status_sequence CHECK (sequence_number >= 1),
    CONSTRAINT CK_run_status_json CHECK (error_json IS NULL OR ISJSON(error_json) = 1)
);
GO

IF OBJECT_ID(N'pricing.run_output', N'U') IS NULL
CREATE TABLE pricing.run_output (
    run_output_id uniqueidentifier NOT NULL CONSTRAINT DF_run_output_id DEFAULT NEWSEQUENTIALID(),
    run_id uniqueidentifier NOT NULL,
    run_quote_id uniqueidentifier NULL,
    output_kind_code nvarchar(50) NOT NULL,
    object_id uniqueidentifier NOT NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_run_output_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_run_output PRIMARY KEY CLUSTERED (run_output_id),
    CONSTRAINT UQ_run_output UNIQUE (run_id, run_quote_id, output_kind_code, object_id),
    CONSTRAINT FK_run_output_run FOREIGN KEY (run_id) REFERENCES pricing.run(run_id),
    CONSTRAINT FK_run_output_quote FOREIGN KEY (run_quote_id) REFERENCES pricing.run_quote(run_quote_id),
    CONSTRAINT FK_run_output_object FOREIGN KEY (object_id) REFERENCES pricing.stored_object(object_id)
);
GO

/* ---------- Members and lineage ---------- */
IF OBJECT_ID(N'pricing.member_identity', N'U') IS NULL
CREATE TABLE pricing.member_identity (
    member_id uniqueidentifier NOT NULL CONSTRAINT DF_member_id DEFAULT NEWSEQUENTIALID(),
    scheme_id uniqueidentifier NOT NULL,
    employee_number nvarchar(100) NULL,
    protected_id_hash varbinary(32) NULL,
    member_name nvarchar(200) NULL,
    date_of_birth date NULL,
    gender_code nvarchar(30) NULL,
    is_active bit NOT NULL CONSTRAINT DF_member_active DEFAULT (1),
    created_at datetime2(7) NOT NULL CONSTRAINT DF_member_created DEFAULT SYSUTCDATETIME(),
    updated_at datetime2(7) NULL,
    row_version rowversion NOT NULL,
    CONSTRAINT PK_member_identity PRIMARY KEY CLUSTERED (member_id),
    CONSTRAINT FK_member_scheme FOREIGN KEY (scheme_id) REFERENCES pricing.scheme(scheme_id)
);
GO

IF OBJECT_ID(N'pricing.run_member', N'U') IS NULL
CREATE TABLE pricing.run_member (
    run_member_id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_run_member PRIMARY KEY CLUSTERED,
    run_quote_id uniqueidentifier NOT NULL,
    member_id uniqueidentifier NULL,
    source_object_id uniqueidentifier NOT NULL,
    source_role_code nvarchar(50) NOT NULL,
    source_row_index int NOT NULL,
    raw_member_json nvarchar(max) NULL,
    scheme_category_id uniqueidentifier NULL,
    match_method_code nvarchar(30) NULL,
    match_confidence decimal(9,8) NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_run_member_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_run_member_source UNIQUE (
        run_quote_id,
        source_object_id,
        source_role_code,
        source_row_index
    ),
    CONSTRAINT FK_run_member_quote FOREIGN KEY (run_quote_id) REFERENCES pricing.run_quote(run_quote_id),
    CONSTRAINT FK_run_member_identity FOREIGN KEY (member_id) REFERENCES pricing.member_identity(member_id),
    CONSTRAINT FK_run_member_object FOREIGN KEY (source_object_id) REFERENCES pricing.stored_object(object_id),
    CONSTRAINT FK_run_member_category FOREIGN KEY (scheme_category_id) REFERENCES pricing.scheme_category(scheme_category_id),
    CONSTRAINT CK_run_member_row CHECK (source_row_index >= 0),
    CONSTRAINT CK_run_member_confidence CHECK (match_confidence IS NULL OR match_confidence BETWEEN 0 AND 1),
    CONSTRAINT CK_run_member_json CHECK (raw_member_json IS NULL OR ISJSON(raw_member_json) = 1)
);
GO

/* Upgrade existing run_member lineage for embedded source roles. */
IF COL_LENGTH(
    N'pricing.run_member',
    N'source_role_code'
) IS NULL
BEGIN
    ALTER TABLE pricing.run_member
        ADD source_role_code nvarchar(50) NULL;

    UPDATE pricing.run_member
    SET source_role_code = N'legacy'
    WHERE source_role_code IS NULL;

    ALTER TABLE pricing.run_member
        ALTER COLUMN source_role_code
        nvarchar(50) NOT NULL;
END;
GO

IF EXISTS (
    SELECT 1
    FROM sys.key_constraints kc
    WHERE kc.parent_object_id =
        OBJECT_ID(N'pricing.run_member')
      AND kc.name = N'UQ_run_member_source'
      AND (
          SELECT COUNT(*)
          FROM sys.index_columns ic
          WHERE ic.object_id =
              kc.parent_object_id
            AND ic.index_id =
              kc.unique_index_id
            AND ic.key_ordinal > 0
      ) <> 4
)
BEGIN
    ALTER TABLE pricing.run_member
        DROP CONSTRAINT UQ_run_member_source;
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.key_constraints
    WHERE parent_object_id =
        OBJECT_ID(N'pricing.run_member')
      AND name = N'UQ_run_member_source'
)
BEGIN
    ALTER TABLE pricing.run_member
        ADD CONSTRAINT UQ_run_member_source
        UNIQUE (
            run_quote_id,
            source_object_id,
            source_role_code,
            source_row_index
        );
END;
GO

IF OBJECT_ID(N'pricing.member_edit', N'U') IS NULL
CREATE TABLE pricing.member_edit (
    member_edit_id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_member_edit PRIMARY KEY CLUSTERED,
    run_member_id bigint NOT NULL,
    field_name nvarchar(128) NOT NULL,
    old_value_json nvarchar(max) NULL,
    new_value_json nvarchar(max) NULL,
    edit_source_code nvarchar(30) NOT NULL,
    edit_status_code nvarchar(30) NOT NULL,
    rule_code nvarchar(100) NULL,
    model_version nvarchar(50) NULL,
    created_by uniqueidentifier NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_member_edit_created DEFAULT SYSUTCDATETIME(),
    decided_by uniqueidentifier NULL,
    decided_at datetime2(7) NULL,
    CONSTRAINT FK_member_edit_member FOREIGN KEY (run_member_id) REFERENCES pricing.run_member(run_member_id),
    CONSTRAINT FK_member_edit_creator FOREIGN KEY (created_by) REFERENCES pricing.staff(staff_id),
    CONSTRAINT FK_member_edit_decider FOREIGN KEY (decided_by) REFERENCES pricing.staff(staff_id),
    CONSTRAINT CK_member_edit_old_json CHECK (old_value_json IS NULL OR ISJSON(old_value_json) = 1),
    CONSTRAINT CK_member_edit_new_json CHECK (new_value_json IS NULL OR ISJSON(new_value_json) = 1),
    CONSTRAINT CK_member_edit_decision CHECK (decided_at IS NULL OR decided_by IS NOT NULL)
);
GO

/* ---------- Results at two grains ---------- */
IF OBJECT_ID(N'pricing.member_pricing_result', N'U') IS NULL
CREATE TABLE pricing.member_pricing_result (
    member_pricing_result_id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_member_pricing_result PRIMARY KEY CLUSTERED,
    run_quote_id uniqueidentifier NOT NULL,
    run_member_id bigint NOT NULL,
    quote_product_id uniqueidentifier NOT NULL,
    category_config_id uniqueidentifier NULL,
    rate_basic decimal(18,10) NULL,
    pre_tax_cover decimal(19,4) NULL,
    total_cover decimal(19,4) NULL,
    technical_premium decimal(19,4) NULL,
    co_premium decimal(19,4) NULL,
    waiver_premium decimal(19,4) NULL,
    prb_premium decimal(19,4) NULL,
    qx decimal(18,10) NULL,
    profit_margin_amount decimal(19,4) NULL,
    total_annual_premium decimal(19,4) NULL,
    reporting_incidence decimal(18,10) NULL,
    result_json nvarchar(max) NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_member_result_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_member_result UNIQUE (run_quote_id, run_member_id, quote_product_id),
    CONSTRAINT FK_member_result_quote FOREIGN KEY (run_quote_id) REFERENCES pricing.run_quote(run_quote_id),
    CONSTRAINT FK_member_result_member FOREIGN KEY (run_member_id) REFERENCES pricing.run_member(run_member_id),
    CONSTRAINT FK_member_result_product FOREIGN KEY (quote_product_id) REFERENCES pricing.quote_product(quote_product_id),
    CONSTRAINT FK_member_result_category FOREIGN KEY (category_config_id) REFERENCES pricing.category_config(category_config_id),
    CONSTRAINT CK_member_result_json CHECK (result_json IS NULL OR ISJSON(result_json) = 1)
);
GO


/* ---------- Extended Family Cover rate-card results ---------- */
IF OBJECT_ID(N'pricing.ext_fc_rate_result', N'U') IS NULL
CREATE TABLE pricing.ext_fc_rate_result (
    ext_fc_rate_result_id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ext_fc_rate_result PRIMARY KEY CLUSTERED,
    run_quote_id uniqueidentifier NOT NULL,
    quote_product_id uniqueidentifier NOT NULL,
    category_config_id uniqueidentifier NOT NULL,
    relative_type nvarchar(50) NOT NULL,
    band_index int NOT NULL,
    start_age decimal(9,4) NOT NULL,
    end_age decimal(9,4) NOT NULL,
    cover decimal(19,4) NOT NULL,
    risk_premium_per_life_pm decimal(19,8) NOT NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_ext_fc_rate_result_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_ext_fc_rate_result UNIQUE (
        run_quote_id,
        quote_product_id,
        category_config_id,
        relative_type,
        band_index
    ),
    CONSTRAINT FK_ext_fc_rate_result_quote FOREIGN KEY (run_quote_id) REFERENCES pricing.run_quote(run_quote_id),
    CONSTRAINT FK_ext_fc_rate_result_product FOREIGN KEY (quote_product_id) REFERENCES pricing.quote_product(quote_product_id),
    CONSTRAINT FK_ext_fc_rate_result_category FOREIGN KEY (category_config_id) REFERENCES pricing.category_config(category_config_id),
    CONSTRAINT CK_ext_fc_rate_result_band CHECK (band_index >= 0),
    CONSTRAINT CK_ext_fc_rate_result_ages CHECK (start_age >= 0 AND end_age >= start_age),
    CONSTRAINT CK_ext_fc_rate_result_cover CHECK (cover >= 0),
    CONSTRAINT CK_ext_fc_rate_result_premium CHECK (risk_premium_per_life_pm >= 0)
);
GO

IF OBJECT_ID(N'pricing.pricing_result', N'U') IS NULL
CREATE TABLE pricing.pricing_result (
    pricing_result_id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_pricing_result PRIMARY KEY CLUSTERED,
    run_quote_id uniqueidentifier NOT NULL,
    quote_product_id uniqueidentifier NOT NULL,
    category_config_id uniqueidentifier NULL,
    quote_context_code nvarchar(50) NOT NULL,
    gross_premium decimal(19,4) NULL,
    net_premium decimal(19,4) NULL,
    admin_fees decimal(19,4) NULL,
    profit_fees decimal(19,4) NULL,
    co_premium decimal(19,4) NULL,
    ctc_premium decimal(19,4) NULL,
    pro_premium decimal(19,4) NULL,
    average_age decimal(9,4) NULL,
    number_of_members int NOT NULL,
    gender_split_json nvarchar(max) NULL,
    total_salary decimal(19,4) NULL,
    total_cover decimal(19,4) NULL,
    incidence_tech decimal(18,10) NULL,
    acaf_tech decimal(18,10) NULL,
    annuity_tech decimal(19,8) NULL,
    config_hash char(64) NOT NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_pricing_result_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_pricing_result UNIQUE (run_quote_id, quote_product_id, category_config_id, quote_context_code),
    CONSTRAINT FK_pricing_result_quote FOREIGN KEY (run_quote_id) REFERENCES pricing.run_quote(run_quote_id),
    CONSTRAINT FK_pricing_result_product FOREIGN KEY (quote_product_id) REFERENCES pricing.quote_product(quote_product_id),
    CONSTRAINT FK_pricing_result_category FOREIGN KEY (category_config_id) REFERENCES pricing.category_config(category_config_id),
    CONSTRAINT CK_pricing_result_members CHECK (number_of_members >= 0),
    CONSTRAINT CK_pricing_result_gender_json CHECK (gender_split_json IS NULL OR ISJSON(gender_split_json) = 1),
    CONSTRAINT CK_pricing_result_hash CHECK (config_hash NOT LIKE '%[^0-9A-Fa-f]%' AND LEN(config_hash) = 64)
);
GO

/* ---------- Reproducibility snapshots ---------- */
IF OBJECT_ID(N'pricing.scheme_snapshot', N'U') IS NULL
CREATE TABLE pricing.scheme_snapshot (
    scheme_snapshot_id uniqueidentifier NOT NULL CONSTRAINT DF_scheme_snapshot_id DEFAULT NEWSEQUENTIALID(),
    run_quote_id uniqueidentifier NOT NULL,
    scheme_id uniqueidentifier NOT NULL,
    snapshot_json nvarchar(max) NOT NULL,
    schema_version nvarchar(30) NOT NULL,
    snapshot_hash char(64) NOT NULL,
    created_at datetime2(7) NOT NULL CONSTRAINT DF_scheme_snapshot_created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_scheme_snapshot PRIMARY KEY CLUSTERED (scheme_snapshot_id),
    CONSTRAINT UQ_scheme_snapshot_quote UNIQUE (run_quote_id),
    CONSTRAINT FK_scheme_snapshot_run_quote FOREIGN KEY (run_quote_id) REFERENCES pricing.run_quote(run_quote_id),
    CONSTRAINT FK_scheme_snapshot_scheme FOREIGN KEY (scheme_id) REFERENCES pricing.scheme(scheme_id),
    CONSTRAINT CK_scheme_snapshot_json CHECK (ISJSON(snapshot_json) = 1),
    CONSTRAINT CK_scheme_snapshot_hash CHECK (snapshot_hash NOT LIKE '%[^0-9A-Fa-f]%' AND LEN(snapshot_hash) = 64)
);
GO

/* ---------- Operational indexes ---------- */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'pricing.quote') AND name = N'IX_quote_scheme')
    CREATE INDEX IX_quote_scheme ON pricing.quote(scheme_id, is_active);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'pricing.quote_version') AND name = N'IX_quote_version_status')
    CREATE INDEX IX_quote_version_status ON pricing.quote_version(status_code, created_at);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'pricing.stored_object') AND name = N'IX_stored_object_sha256')
    CREATE INDEX IX_stored_object_sha256 ON pricing.stored_object(sha256);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'pricing.run') AND name = N'IX_run_status_created')
    CREATE INDEX IX_run_status_created ON pricing.run(status_code, created_at DESC);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'pricing.run_quote') AND name = N'IX_run_quote_version')
    CREATE INDEX IX_run_quote_version ON pricing.run_quote(quote_version_id, status_code);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'pricing.run_status_event') AND name = N'IX_run_status_event_quote')
    CREATE INDEX IX_run_status_event_quote ON pricing.run_status_event(run_quote_id, occurred_at);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'pricing.member_identity') AND name = N'IX_member_identity_scheme_hash')
    CREATE INDEX IX_member_identity_scheme_hash ON pricing.member_identity(scheme_id, protected_id_hash);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'pricing.run_member') AND name = N'IX_run_member_quote')
    CREATE INDEX IX_run_member_quote ON pricing.run_member(run_quote_id, member_id);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'pricing.member_pricing_result') AND name = N'IX_member_result_quote_product')
    CREATE INDEX IX_member_result_quote_product ON pricing.member_pricing_result(run_quote_id, quote_product_id) INCLUDE (total_cover, technical_premium, total_annual_premium);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'pricing.pricing_result') AND name = N'IX_pricing_result_quote_product')
    CREATE INDEX IX_pricing_result_quote_product ON pricing.pricing_result(run_quote_id, quote_product_id, category_config_id);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'pricing.ext_fc_rate_result') AND name = N'IX_ext_fc_rate_result_quote_product')
    CREATE INDEX IX_ext_fc_rate_result_quote_product ON pricing.ext_fc_rate_result(run_quote_id, quote_product_id, category_config_id);
GO

/* ---------- Seed stable execution statuses ---------- */
MERGE pricing.status_code AS target
USING (VALUES
    (N'QUEUED',       N'Queued',       0, 0, 10),
    (N'VALIDATING',   N'Validating',   0, 0, 20),
    (N'VALIDATED',    N'Validated',    0, 0, 30),
    (N'PRICING',      N'Pricing',      0, 0, 40),
    (N'PERSISTING',   N'Persisting',   0, 0, 50),
    (N'COMPLETED',    N'Completed',    1, 1, 60),
    (N'PARTIAL',      N'Partial',      1, 0, 70),
    (N'FAILED',       N'Failed',       1, 0, 80),
    (N'CANCELLED',    N'Cancelled',    1, 0, 90)
) AS source(status_code, display_name, is_terminal, is_success, sort_order)
ON target.status_code = source.status_code
WHEN MATCHED THEN UPDATE SET
    display_name = source.display_name,
    is_terminal = source.is_terminal,
    is_success = source.is_success,
    sort_order = source.sort_order,
    is_active = 1
WHEN NOT MATCHED THEN INSERT (status_code, display_name, is_terminal, is_success, sort_order)
VALUES (source.status_code, source.display_name, source.is_terminal, source.is_success, source.sort_order);
GO

/* ---------- Deployment verification ---------- */
DECLARE @expected int = 30;
DECLARE @actual int = (
    SELECT COUNT(*)
    FROM sys.tables t
    JOIN sys.schemas s ON s.schema_id = t.schema_id
    WHERE s.name = N'pricing'
);
IF @actual < @expected
    THROW 51000, 'GAP Pricing schema deployment incomplete: expected at least 30 pricing tables.', 1;
GO

PRINT 'GAP Pricing Engine production schema v1 deployed successfully.';
GO
