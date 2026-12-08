CREATE SCHEMA IF NOT EXISTS dbo;

CREATE TABLE IF NOT EXISTS dbo.member_match_queue (
    queue_id uuid NOT NULL,
    run_id uuid NOT NULL,
    candidate_member_id uuid NULL,
    incoming_name varchar(200) NULL,
    incoming_dob date NULL,
    incoming_gender varchar(1) NULL,
    similarity_score double precision NULL,
    status varchar(20) NOT NULL DEFAULT 'pending',
    reviewed_by varchar(100) NULL,
    reviewed_at timestamp with time zone NULL,
    created_at timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT PK_member_match_queue PRIMARY KEY (queue_id),
    CONSTRAINT FK_member_match_queue_candidate_member
        FOREIGN KEY (candidate_member_id) REFERENCES dbo.member_identity(member_id),
    CONSTRAINT FK_member_match_queue_run
        FOREIGN KEY (run_id) REFERENCES dbo.run(run_id)
);
