CREATE TABLE IF NOT EXISTS pricing.case_ (
    case_id uuid NOT NULL CONSTRAINT DF_case_id DEFAULT gen_random_uuid(),
    chorus_quote_number varchar(30) NULL,
    chorus_gapq varchar(30) NULL,
    tender_number varchar(50) NULL,
    created_at timestamp with time zone NOT NULL CONSTRAINT DF_case_created DEFAULT CURRENT_TIMESTAMP,
    created_by uuid NULL,
    CONSTRAINT PK_case PRIMARY KEY (case_id),
    CONSTRAINT FK_case_created_by FOREIGN KEY (created_by) REFERENCES pricing.staff(staff_id)
);
