CREATE SCHEMA IF NOT EXISTS dbo;

CREATE TABLE IF NOT EXISTS dbo.member_snapshot (
    snapshot_id uuid NOT NULL,
    member_id uuid NOT NULL,
    run_id uuid NOT NULL,
    raw_name varchar(200) NULL,
    raw_dob date NULL,
    raw_salary double precision NULL,
    source_sheet varchar(50) NULL,
    created_at timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT PK_member_snapshot PRIMARY KEY (snapshot_id),
    CONSTRAINT FK_member_snapshot_member
        FOREIGN KEY (member_id) REFERENCES dbo.member_identity(member_id),
    CONSTRAINT FK_member_snapshot_run
        FOREIGN KEY (run_id) REFERENCES dbo.run(run_id)
);
