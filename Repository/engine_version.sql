CREATE TABLE IF NOT EXISTS pricing.engine_version (
    engine_version_id uuid NOT NULL CONSTRAINT DF_engine_version_id DEFAULT gen_random_uuid(),
    version_code varchar(50) NOT NULL,
    image_tag varchar(200) NULL,
    git_commit_hash char(40) NOT NULL,
    dependency_lock_hash char(64) NULL,
    created_at timestamp with time zone NOT NULL CONSTRAINT DF_engine_version_created DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT PK_engine_version PRIMARY KEY (engine_version_id),
    CONSTRAINT UQ_engine_version UNIQUE (git_commit_hash, image_tag)
);
