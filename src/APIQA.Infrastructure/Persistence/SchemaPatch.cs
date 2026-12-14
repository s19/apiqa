using Microsoft.EntityFrameworkCore;

namespace APIQA.Infrastructure.Persistence;

public static class SchemaPatch
{
    public static async Task EnsureAsync(APIQADbContext db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS environment varchar(64);
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS team varchar(128);
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS base_url varchar(1024);
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS second_base_url varchar(1024) NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS allow_http boolean NOT NULL DEFAULT false;
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS local_source_path varchar(1024) NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS gitlab_username varchar(255) NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS gitlab_password_protected text NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS open_api_url varchar(1024);

            CREATE TABLE IF NOT EXISTS target_auth (
                id uuid PRIMARY KEY,
                project_id uuid NOT NULL UNIQUE REFERENCES projects(id) ON DELETE CASCADE,
                username varchar(255),
                password_protected text,
                static_token_protected text,
                login_path varchar(512),
                username_field varchar(64),
                password_field varchar(64),
                token_field varchar(64),
                token_header varchar(64),
                token_scheme varchar(32),
                updated_at timestamp NOT NULL DEFAULT NOW()
            );

            CREATE TABLE IF NOT EXISTS assessment_runs (
                id uuid PRIMARY KEY,
                project_id uuid NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                status varchar(32) NOT NULL,
                progress int NOT NULL DEFAULT 0,
                score double precision,
                threshold double precision NOT NULL,
                threshold_is_default boolean NOT NULL DEFAULT true,
                threshold_source varchar(16),
                gate_status varchar(16),
                verdict varchar(16),
                gate_reason varchar(64),
                build_result varchar(16),
                passed boolean NOT NULL DEFAULT false,
                sub_scores jsonb,
                warnings jsonb,
                not_measured jsonb,
                endpoints jsonb,
                trigger varchar(32),
                fail_on_warn boolean NOT NULL DEFAULT true,
                error text,
                created_at timestamp NOT NULL DEFAULT NOW(),
                finished_at timestamp
            );
            CREATE INDEX IF NOT EXISTS idx_assessment_runs_project_id ON assessment_runs(project_id);
            ALTER TABLE assessment_runs ADD COLUMN IF NOT EXISTS started_by varchar(255);
            UPDATE assessment_runs SET started_by = 'operator1' WHERE started_by IS NULL;

            ALTER TABLE quality_gate_configs ADD COLUMN IF NOT EXISTS weight_perf double precision NOT NULL DEFAULT 0.12;
            ALTER TABLE quality_gate_configs ADD COLUMN IF NOT EXISTS weight_rel double precision NOT NULL DEFAULT 0.24;
            ALTER TABLE quality_gate_configs ADD COLUMN IF NOT EXISTS weight_scal double precision NOT NULL DEFAULT 0.09;
            ALTER TABLE quality_gate_configs ADD COLUMN IF NOT EXISTS weight_func double precision NOT NULL DEFAULT 0.17;
            ALTER TABLE quality_gate_configs ADD COLUMN IF NOT EXISTS weight_sec double precision NOT NULL DEFAULT 0.25;
            ALTER TABLE quality_gate_configs ADD COLUMN IF NOT EXISTS weight_comp double precision NOT NULL DEFAULT 0.05;
            ALTER TABLE quality_gate_configs ADD COLUMN IF NOT EXISTS weight_doc double precision NOT NULL DEFAULT 0.04;
            ALTER TABLE quality_gate_configs ADD COLUMN IF NOT EXISTS weight_port double precision NOT NULL DEFAULT 0.04;

            CREATE TABLE IF NOT EXISTS quality_score_profiles (
                id uuid PRIMARY KEY,
                name varchar(255) NOT NULL UNIQUE,
                weight_perf double precision NOT NULL,
                weight_rel double precision NOT NULL,
                weight_scal double precision NOT NULL,
                weight_func double precision NOT NULL,
                weight_sec double precision NOT NULL,
                weight_comp double precision NOT NULL,
                weight_doc double precision NOT NULL,
                weight_port double precision NOT NULL,
                updated_at timestamp NOT NULL DEFAULT NOW()
            );
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS quality_score_id uuid REFERENCES quality_score_profiles(id) ON DELETE SET NULL;

            CREATE TABLE IF NOT EXISTS quality_threshold_profiles (
                id uuid PRIMARY KEY,
                name varchar(255) NOT NULL UNIQUE,
                pass_threshold double precision NOT NULL,
                warn_threshold double precision NOT NULL,
                min_security_score double precision NOT NULL,
                sla_p95_ms int NOT NULL,
                sla_p50_ms int NOT NULL,
                target_rps int NOT NULL,
                updated_at timestamp NOT NULL DEFAULT NOW()
            );
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS quality_threshold_id uuid REFERENCES quality_threshold_profiles(id) ON DELETE SET NULL;
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS source_location varchar(1024);
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS ssh_host varchar(255) NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS ssh_username varchar(255) NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS ssh_password_protected text NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS ssh_linux_command text NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS ssh_windows_command text NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS target_server varchar(255) NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS server_memory varchar(255) NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS server_ram varchar(255) NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS server_os varchar(255) NOT NULL DEFAULT '';
            ALTER TABLE projects ADD COLUMN IF NOT EXISTS test_iin varchar(32) NOT NULL DEFAULT '';
            UPDATE projects SET source_location = '' WHERE source_location IS NULL;
            ALTER TABLE projects ALTER COLUMN source_location SET DEFAULT '';

            ALTER TABLE assessment_runs ADD COLUMN IF NOT EXISTS response_log text;
            CREATE TABLE IF NOT EXISTS response_logs (
                id uuid PRIMARY KEY,
                project_id uuid NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                run_id uuid REFERENCES assessment_runs(id) ON DELETE CASCADE,
                message text NOT NULL,
                body text,
                created_at timestamp NOT NULL DEFAULT NOW()
            );
            CREATE INDEX IF NOT EXISTS idx_response_logs_project_id ON response_logs(project_id, created_at DESC);

            CREATE TABLE IF NOT EXISTS user_profiles (
                username varchar(255) PRIMARY KEY,
                full_name_ru varchar(255) NOT NULL,
                full_name_kz varchar(255) NOT NULL,
                short_name_ru varchar(255) NOT NULL,
                short_name_kz varchar(255) NOT NULL
            );
            """, ct);
    }
}
