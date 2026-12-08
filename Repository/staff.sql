CREATE TABLE IF NOT EXISTS pricing.staff (
    staff_id uuid NOT NULL CONSTRAINT DF_staff_id DEFAULT gen_random_uuid(),
    full_name varchar(200) NOT NULL,
    email varchar(320) NOT NULL,
    is_active boolean NOT NULL CONSTRAINT DF_staff_active DEFAULT TRUE,
    created_at timestamp with time zone NOT NULL CONSTRAINT DF_staff_created DEFAULT CURRENT_TIMESTAMP,
    updated_at timestamp with time zone NULL,
    row_version bigint NOT NULL DEFAULT 1,
    CONSTRAINT PK_staff PRIMARY KEY (staff_id),
    CONSTRAINT UQ_staff_email UNIQUE (email)
);

DROP TRIGGER IF EXISTS trg_staff_row_version ON pricing.staff;
CREATE TRIGGER trg_staff_row_version
BEFORE UPDATE ON pricing.staff
FOR EACH ROW EXECUTE FUNCTION pricing.increment_row_version();
