CREATE TABLE IF NOT EXISTS pricing.assumption_version (
    assumption_version_id uuid NOT NULL CONSTRAINT DF_assumption_version_id DEFAULT gen_random_uuid(),
    version_code varchar(50) NOT NULL CONSTRAINT UQ_assumption_version_code UNIQUE,
    manifest_object_id uuid NOT NULL,
    bundle_hash char(64) NOT NULL,
    created_at timestamp with time zone NOT NULL CONSTRAINT DF_assumption_version_created DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT PK_assumption_version PRIMARY KEY (assumption_version_id),
    CONSTRAINT FK_assumption_manifest FOREIGN KEY (manifest_object_id) REFERENCES pricing.stored_object(object_id),
    CONSTRAINT CK_assumption_hash CHECK (bundle_hash !~ '[^0-9A-Fa-f]' AND length(bundle_hash) = 64)
);
