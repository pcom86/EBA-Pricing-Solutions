CREATE TABLE IF NOT EXISTS pricing.scheme_category (
    scheme_category_id uuid NOT NULL CONSTRAINT DF_scheme_category_id DEFAULT gen_random_uuid(),
    quote_version_id uuid NOT NULL,
    category_number int NOT NULL,
    category_name varchar(200) NOT NULL,
    category_flag varchar(50) NULL,
    created_at timestamp with time zone NOT NULL CONSTRAINT DF_scheme_category_created DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT PK_scheme_category PRIMARY KEY (scheme_category_id),
    CONSTRAINT UQ_scheme_category UNIQUE (quote_version_id, category_number),
    CONSTRAINT FK_scheme_category_version FOREIGN KEY (quote_version_id) REFERENCES pricing.quote_version(quote_version_id),
    CONSTRAINT CK_scheme_category_number CHECK (category_number >= 1)
);
