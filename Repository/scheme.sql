CREATE TABLE IF NOT EXISTS pricing.scheme (
    scheme_id uuid NOT NULL CONSTRAINT DF_scheme_id DEFAULT gen_random_uuid(),
    case_id uuid NULL,
    scheme_business_key varchar(200) NOT NULL,
    scheme_name varchar(200) NOT NULL,
    client_status_code varchar(50) NULL,
    broker_code varchar(50) NULL,
    branch_code varchar(50) NULL,
    client_manager_staff_id uuid NULL,
    industry_code varchar(50) NULL,
    region_json jsonb NULL,
    is_active boolean NOT NULL CONSTRAINT DF_scheme_active DEFAULT TRUE,
    created_at timestamp with time zone NOT NULL CONSTRAINT DF_scheme_created DEFAULT CURRENT_TIMESTAMP,
    updated_at timestamp with time zone NULL,
    created_by uuid NULL,
    updated_by uuid NULL,
    row_version bigint NOT NULL DEFAULT 1,
    CONSTRAINT PK_scheme PRIMARY KEY (scheme_id),
    CONSTRAINT UQ_scheme_business_key UNIQUE (scheme_business_key),
    CONSTRAINT FK_scheme_case FOREIGN KEY (case_id) REFERENCES pricing.case_(case_id),
    CONSTRAINT FK_scheme_manager FOREIGN KEY (client_manager_staff_id) REFERENCES pricing.staff(staff_id),
    CONSTRAINT FK_scheme_created_by FOREIGN KEY (created_by) REFERENCES pricing.staff(staff_id),
    CONSTRAINT FK_scheme_updated_by FOREIGN KEY (updated_by) REFERENCES pricing.staff(staff_id),
    CONSTRAINT CK_scheme_region_json CHECK (region_json IS NULL OR jsonb_typeof(region_json) IN ('object', 'array'))
);

DROP TRIGGER IF EXISTS trg_scheme_row_version ON pricing.scheme;
CREATE TRIGGER trg_scheme_row_version
BEFORE UPDATE ON pricing.scheme
FOR EACH ROW EXECUTE FUNCTION pricing.increment_row_version();
