CREATE SCHEMA IF NOT EXISTS dbo;

CREATE TABLE IF NOT EXISTS dbo.member_sheet_manifest (
    run_id uuid NOT NULL,
    sheet_name varchar(50) NOT NULL,
    s3_key varchar(1000) NOT NULL,
    row_count integer NOT NULL,
    col_count integer NOT NULL,
    columns_json jsonb NOT NULL,
    CONSTRAINT PK_member_sheet_manifest PRIMARY KEY (run_id, sheet_name),
    CONSTRAINT FK_member_sheet_manifest_run
        FOREIGN KEY (run_id) REFERENCES dbo.run(run_id),
    CONSTRAINT CK_member_sheet_manifest_json
        CHECK (jsonb_typeof(columns_json) IN ('object', 'array'))
);
