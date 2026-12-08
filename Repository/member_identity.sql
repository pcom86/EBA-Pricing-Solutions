CREATE TABLE IF NOT EXISTS pricing.member_identity (
    member_id uuid NOT NULL CONSTRAINT DF_member_id DEFAULT gen_random_uuid(),
    scheme_id uuid NOT NULL,
    employee_number varchar(100) NULL,
    protected_id_hash bytea NULL CONSTRAINT CK_member_identity_protected_hash_length CHECK (protected_id_hash IS NULL OR octet_length(protected_id_hash) = 32),
    member_name varchar(200) NULL,
    date_of_birth date NULL,
    gender_code varchar(30) NULL,
    is_active boolean NOT NULL CONSTRAINT DF_member_active DEFAULT TRUE,
    created_at timestamp with time zone NOT NULL CONSTRAINT DF_member_created DEFAULT CURRENT_TIMESTAMP,
    updated_at timestamp with time zone NULL,
    row_version bigint NOT NULL DEFAULT 1,
    CONSTRAINT PK_member_identity PRIMARY KEY (member_id),
    CONSTRAINT FK_member_scheme FOREIGN KEY (scheme_id) REFERENCES pricing.scheme(scheme_id)
);

DROP TRIGGER IF EXISTS trg_member_identity_row_version ON pricing.member_identity;
CREATE TRIGGER trg_member_identity_row_version
BEFORE UPDATE ON pricing.member_identity
FOR EACH ROW EXECUTE FUNCTION pricing.increment_row_version();
