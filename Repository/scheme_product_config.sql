CREATE SCHEMA IF NOT EXISTS dbo;

CREATE TABLE IF NOT EXISTS dbo.scheme_product_config (
    scheme_id uuid NOT NULL,
    product varchar(100) NOT NULL,
    is_priced_product boolean NOT NULL DEFAULT FALSE,
    rating varchar(50) NULL,
    pricing_basis double precision NULL,
    fees_priced double precision NULL,
    basic_fees double precision NULL,
    profit_refund_loading_by_product double precision NULL,
    rate_basis_by_product double precision NULL,
    express_over_gla boolean NULL,
    category_split varchar(50) NULL,
    scheme_codes varchar(50) NULL,
    CONSTRAINT PK_scheme_product_config_v2 PRIMARY KEY (scheme_id, product),
    CONSTRAINT FK_scheme_product_config_v2_scheme
        FOREIGN KEY (scheme_id) REFERENCES dbo.scheme(scheme_id)
);
