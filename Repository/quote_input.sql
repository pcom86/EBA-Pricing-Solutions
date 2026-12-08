CREATE TABLE IF NOT EXISTS pricing.quote_input (
    quote_input_id uuid NOT NULL CONSTRAINT DF_quote_input_id DEFAULT gen_random_uuid(),
    quote_version_id uuid NOT NULL,
    quote_product_id uuid NULL,
    input_number int NOT NULL,
    input_role_code varchar(50) NOT NULL,
    input_type_code varchar(50) NOT NULL,
    input_source_code varchar(50) NOT NULL,
    object_id uuid NOT NULL,
    schema_version varchar(30) NULL,
    created_at timestamp with time zone NOT NULL CONSTRAINT DF_quote_input_created DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT PK_quote_input PRIMARY KEY (quote_input_id),
    CONSTRAINT UQ_quote_input_number UNIQUE (quote_version_id, input_number),
    CONSTRAINT FK_quote_input_version FOREIGN KEY (quote_version_id) REFERENCES pricing.quote_version(quote_version_id),
    CONSTRAINT FK_quote_input_product FOREIGN KEY (quote_product_id) REFERENCES pricing.quote_product(quote_product_id),
    CONSTRAINT FK_quote_input_object FOREIGN KEY (object_id) REFERENCES pricing.stored_object(object_id),
    CONSTRAINT CK_quote_input_number CHECK (input_number >= 1)
);
