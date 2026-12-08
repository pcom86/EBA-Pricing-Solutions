CREATE TABLE IF NOT EXISTS pricing.run_output (
    run_output_id uuid NOT NULL CONSTRAINT DF_run_output_id DEFAULT gen_random_uuid(),
    run_id uuid NOT NULL,
    run_quote_id uuid NULL,
    output_kind_code varchar(50) NOT NULL,
    object_id uuid NOT NULL,
    created_at timestamp with time zone NOT NULL CONSTRAINT DF_run_output_created DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT PK_run_output PRIMARY KEY (run_output_id),
    CONSTRAINT UQ_run_output UNIQUE (run_id, run_quote_id, output_kind_code, object_id),
    CONSTRAINT FK_run_output_run FOREIGN KEY (run_id) REFERENCES pricing.run(run_id),
    CONSTRAINT FK_run_output_quote FOREIGN KEY (run_quote_id) REFERENCES pricing.run_quote(run_quote_id),
    CONSTRAINT FK_run_output_object FOREIGN KEY (object_id) REFERENCES pricing.stored_object(object_id)
);
