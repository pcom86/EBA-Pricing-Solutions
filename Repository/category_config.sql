CREATE TABLE IF NOT EXISTS pricing.category_config (
    category_config_id uuid NOT NULL CONSTRAINT DF_category_config_id DEFAULT gen_random_uuid(),
    quote_product_id uuid NOT NULL,
    scheme_category_id uuid NOT NULL,
    member_type_code varchar(50) NULL,
    benefit_type_code varchar(50) NULL,
    config_json jsonb NOT NULL,
    config_schema_version varchar(30) NOT NULL,
    config_hash char(64) NOT NULL,
    created_at timestamp with time zone NOT NULL CONSTRAINT DF_category_config_created DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT PK_category_config PRIMARY KEY (category_config_id),
    CONSTRAINT UQ_category_config UNIQUE (quote_product_id, scheme_category_id),
    CONSTRAINT FK_category_config_product FOREIGN KEY (quote_product_id) REFERENCES pricing.quote_product(quote_product_id),
    CONSTRAINT FK_category_config_category FOREIGN KEY (scheme_category_id) REFERENCES pricing.scheme_category(scheme_category_id),
    CONSTRAINT CK_category_config_json CHECK (jsonb_typeof(config_json) IN ('object', 'array')),
    CONSTRAINT CK_category_config_hash CHECK (config_hash !~ '[^0-9A-Fa-f]' AND length(config_hash) = 64)
);
