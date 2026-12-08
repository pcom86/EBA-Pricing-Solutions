CREATE TABLE IF NOT EXISTS pricing.code_set (
    code_set_name varchar(50) NOT NULL,
    code varchar(50) NOT NULL,
    display_name varchar(150) NOT NULL,
    sort_order smallint NOT NULL CONSTRAINT DF_code_set_sort DEFAULT (0),
    is_active boolean NOT NULL CONSTRAINT DF_code_set_active DEFAULT TRUE,
    metadata_json jsonb NULL,
    CONSTRAINT PK_code_set PRIMARY KEY (code_set_name, code),
    CONSTRAINT CK_code_set_json CHECK (metadata_json IS NULL OR jsonb_typeof(metadata_json) IN ('object', 'array'))
);
