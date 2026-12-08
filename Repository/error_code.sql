CREATE TABLE IF NOT EXISTS pricing.error_code (
    error_code varchar(50) NOT NULL CONSTRAINT PK_error_code PRIMARY KEY,
    display_name varchar(200) NOT NULL,
    severity varchar(20) NOT NULL CONSTRAINT DF_error_severity DEFAULT ('ERROR'),
    is_retryable boolean NOT NULL CONSTRAINT DF_error_retryable DEFAULT FALSE,
    is_active boolean NOT NULL CONSTRAINT DF_error_active DEFAULT TRUE,
    CONSTRAINT CK_error_severity CHECK (severity IN ('INFO','WARNING','ERROR','CRITICAL'))
);
