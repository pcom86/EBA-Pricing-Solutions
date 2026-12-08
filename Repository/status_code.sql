CREATE TABLE IF NOT EXISTS pricing.status_code (
    status_code varchar(30) NOT NULL CONSTRAINT PK_status_code PRIMARY KEY,
    display_name varchar(100) NOT NULL,
    is_terminal boolean NOT NULL CONSTRAINT DF_status_terminal DEFAULT FALSE,
    is_success boolean NOT NULL CONSTRAINT DF_status_success DEFAULT FALSE,
    sort_order smallint NOT NULL CONSTRAINT DF_status_sort DEFAULT (0),
    is_active boolean NOT NULL CONSTRAINT DF_status_active DEFAULT TRUE
);
