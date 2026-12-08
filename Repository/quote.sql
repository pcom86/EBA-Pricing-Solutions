CREATE TABLE IF NOT EXISTS pricing.quote (
    quote_id uuid NOT NULL CONSTRAINT DF_quote_id DEFAULT gen_random_uuid(),
    scheme_id uuid NOT NULL,
    quote_sequence int NOT NULL,
    external_quote_number varchar(50) NULL,
    quote_type_code varchar(50) NOT NULL,
    quote_group_code varchar(50) NOT NULL,
    is_active boolean NOT NULL CONSTRAINT DF_quote_active DEFAULT TRUE,
    created_at timestamp with time zone NOT NULL CONSTRAINT DF_quote_created DEFAULT CURRENT_TIMESTAMP,
    created_by uuid NULL,
    CONSTRAINT PK_quote PRIMARY KEY (quote_id),
    CONSTRAINT UQ_quote_sequence UNIQUE (scheme_id, quote_sequence),
    CONSTRAINT FK_quote_scheme FOREIGN KEY (scheme_id) REFERENCES pricing.scheme(scheme_id),
    CONSTRAINT FK_quote_created_by FOREIGN KEY (created_by) REFERENCES pricing.staff(staff_id),
    CONSTRAINT CK_quote_sequence CHECK (quote_sequence >= 1)
);
