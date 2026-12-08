CREATE TABLE IF NOT EXISTS pricing.scheme_snapshot (
    scheme_snapshot_id uuid NOT NULL CONSTRAINT DF_scheme_snapshot_id DEFAULT gen_random_uuid(),
    run_quote_id uuid NOT NULL,
    scheme_id uuid NOT NULL,
    snapshot_json jsonb NOT NULL,
    schema_version varchar(30) NOT NULL,
    snapshot_hash char(64) NOT NULL,
    created_at timestamp with time zone NOT NULL CONSTRAINT DF_scheme_snapshot_created DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT PK_scheme_snapshot PRIMARY KEY (scheme_snapshot_id),
    CONSTRAINT UQ_scheme_snapshot_quote UNIQUE (run_quote_id),
    CONSTRAINT FK_scheme_snapshot_run_quote FOREIGN KEY (run_quote_id) REFERENCES pricing.run_quote(run_quote_id),
    CONSTRAINT FK_scheme_snapshot_scheme FOREIGN KEY (scheme_id) REFERENCES pricing.scheme(scheme_id),
    CONSTRAINT CK_scheme_snapshot_json CHECK (jsonb_typeof(snapshot_json) IN ('object', 'array')),
    CONSTRAINT CK_scheme_snapshot_hash CHECK (snapshot_hash !~ '[^0-9A-Fa-f]' AND length(snapshot_hash) = 64)
);
