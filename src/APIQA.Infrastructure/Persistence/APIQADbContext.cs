using APIQA.Domain.Entities;
using APIQA.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace APIQA.Infrastructure.Persistence;

public class APIQADbContext : DbContext
{
    public APIQADbContext(DbContextOptions<APIQADbContext> options) : base(options) { }

    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ApiEndpoint> ApiEndpoints => Set<ApiEndpoint>();
    public DbSet<QualityResult> QualityResults => Set<QualityResult>();
    public DbSet<SecurityScanResult> SecurityScanResults => Set<SecurityScanResult>();
    public DbSet<QualityGateConfig> QualityGateConfigs => Set<QualityGateConfig>();
    public DbSet<ZapAlert> ZapAlerts => Set<ZapAlert>();
    public DbSet<AssessmentCriterion> AssessmentCriteria => Set<AssessmentCriterion>();
    public DbSet<TargetAuth> TargetAuths => Set<TargetAuth>();
    public DbSet<AssessmentRun> AssessmentRuns => Set<AssessmentRun>();
    public DbSet<ResponseLog> ResponseLogs => Set<ResponseLog>();
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();
    public DbSet<QualityScoreProfile> QualityScoreProfiles => Set<QualityScoreProfile>();
    public DbSet<QualityThresholdProfile> QualityThresholdProfiles => Set<QualityThresholdProfile>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Project>(e =>
        {
            e.ToTable("projects");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(255).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Description);
            e.Property(x => x.Environment).HasMaxLength(64);
            e.Property(x => x.Team).HasMaxLength(128);
            e.Property(x => x.BaseUrl).HasColumnName("base_url").HasMaxLength(1024);
            e.Property(x => x.SecondBaseUrl).HasColumnName("second_base_url").HasMaxLength(1024);
            e.Property(x => x.AllowHttp).HasColumnName("allow_http");
            e.Property(x => x.OpenApiUrl).HasColumnName("open_api_url").HasMaxLength(1024);
            e.Property(x => x.SourceLocation).HasColumnName("source_location").HasMaxLength(1024);
            e.Property(x => x.LocalSourcePath).HasColumnName("local_source_path").HasMaxLength(1024);
            e.Property(x => x.GitlabUsername).HasColumnName("gitlab_username").HasMaxLength(255);
            e.Property(x => x.GitlabPasswordProtected).HasColumnName("gitlab_password_protected");
            e.Property(x => x.SshHost).HasColumnName("ssh_host").HasMaxLength(255);
            e.Property(x => x.SshUsername).HasColumnName("ssh_username").HasMaxLength(255);
            e.Property(x => x.SshPasswordProtected).HasColumnName("ssh_password_protected");
            e.Property(x => x.SshLinuxCommand).HasColumnName("ssh_linux_command");
            e.Property(x => x.SshWindowsCommand).HasColumnName("ssh_windows_command");
            e.Property(x => x.TargetServer).HasColumnName("target_server").HasMaxLength(255);
            e.Property(x => x.ServerMemory).HasColumnName("server_memory").HasMaxLength(255);
            e.Property(x => x.ServerRam).HasColumnName("server_ram").HasMaxLength(255);
            e.Property(x => x.ServerOs).HasColumnName("server_os").HasMaxLength(255);
            e.Property(x => x.TestIin).HasColumnName("test_iin").HasMaxLength(32);
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            e.HasMany(x => x.ApiEndpoints).WithOne(x => x.Project).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.GateConfig).WithOne(x => x.Project).HasForeignKey<QualityGateConfig>(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.TargetAuth).WithOne(x => x.Project).HasForeignKey<TargetAuth>(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Runs).WithOne(x => x.Project).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.QualityScoreId).HasColumnName("quality_score_id");
            e.HasOne(x => x.QualityScore).WithMany().HasForeignKey(x => x.QualityScoreId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.QualityThresholdId).HasColumnName("quality_threshold_id");
            e.HasOne(x => x.QualityThreshold).WithMany().HasForeignKey(x => x.QualityThresholdId).OnDelete(DeleteBehavior.SetNull);
        });

        model.Entity<ApiEndpoint>(e =>
        {
            e.ToTable("api_endpoints");
            e.HasKey(x => x.Id);
            e.Property(x => x.ProjectId).HasColumnName("project_id");
            e.Property(x => x.Name).HasMaxLength(255).IsRequired();
            e.Property(x => x.Url).HasMaxLength(1024).IsRequired();
            e.Property(x => x.Method).HasMaxLength(10).IsRequired();
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.HasIndex(x => x.ProjectId);
            e.Ignore(x => x.EffectiveUrl);
        });

        model.Entity<QualityResult>(e =>
        {
            e.ToTable("quality_results");
            e.HasKey(x => x.Id);
            e.Property(x => x.ApiEndpointId).HasColumnName("api_endpoint_id");
            e.Property(x => x.Timestamp).HasColumnName("timestamp");
            e.Property(x => x.OverallScore).HasColumnName("overall_score").HasPrecision(5, 2);
            e.Property(x => x.PerformanceScore).HasColumnName("performance_score").HasPrecision(5, 2);
            e.Property(x => x.ReliabilityScore).HasColumnName("reliability_score").HasPrecision(5, 2);
            e.Property(x => x.ScalabilityScore).HasColumnName("scalability_score").HasPrecision(5, 2);
            e.Property(x => x.FunctionalityScore).HasColumnName("functionality_score").HasPrecision(5, 2);
            e.Property(x => x.SecurityScore).HasColumnName("security_score").HasPrecision(5, 2);
            e.Property(x => x.CompatibilityScore).HasColumnName("compatibility_score").HasPrecision(5, 2);
            e.Property(x => x.DocumentationScore).HasColumnName("documentation_score").HasPrecision(5, 2);
            e.Property(x => x.PortabilityScore).HasColumnName("portability_score").HasPrecision(5, 2);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Metrics).HasColumnType("jsonb");
            e.HasOne(x => x.ApiEndpoint).WithMany(x => x.QualityResults).HasForeignKey(x => x.ApiEndpointId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<SecurityScanResult>(e =>
        {
            e.ToTable("security_scan_results");
            e.HasKey(x => x.Id);
            e.Property(x => x.ApiEndpointId).HasColumnName("api_endpoint_id");
            e.Property(x => x.ScanDate).HasColumnName("scan_date");
            e.Property(x => x.SecurityScore).HasColumnName("security_score").HasPrecision(5, 2);
            e.Property(x => x.HighRiskCount).HasColumnName("high_risk_count");
            e.Property(x => x.MediumRiskCount).HasColumnName("medium_risk_count");
            e.Property(x => x.LowRiskCount).HasColumnName("low_risk_count");
            e.Property(x => x.InformationalCount).HasColumnName("informational_count");
            e.Property(x => x.ScanDurationMs).HasColumnName("scan_duration_ms");
            e.Property(x => x.ZapVersion).HasColumnName("zap_version").HasMaxLength(50);
            e.Property(x => x.ReportObjectKey).HasColumnName("report_object_key");
            e.HasOne(x => x.ApiEndpoint).WithMany(x => x.SecurityScanResults).HasForeignKey(x => x.ApiEndpointId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Alerts).WithOne().HasForeignKey(x => x.SecurityScanResultId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<ZapAlert>(e =>
        {
            e.ToTable("zap_alerts");
            e.HasKey(x => x.Id);
            e.Property(x => x.SecurityScanResultId).HasColumnName("security_scan_result_id");
            e.Property(x => x.AlertId).HasColumnName("alert_id").HasMaxLength(50);
            e.Property(x => x.Name).HasMaxLength(255);
            e.Property(x => x.RiskLevel).HasConversion<string>().HasColumnName("risk_level").HasMaxLength(20);
            e.Property(x => x.Confidence).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.CweId).HasColumnName("cwe_id");
            e.Property(x => x.WascId).HasColumnName("wasc_id");
            e.Ignore(x => x.RiskCode);
            e.Property(x => x.Url).HasMaxLength(2048);
        });

        model.Entity<QualityGateConfig>(e =>
        {
            e.ToTable("quality_gate_configs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.ProjectId).HasColumnName("project_id");
            e.HasIndex(x => x.ProjectId).IsUnique();
            e.Property(x => x.PassThreshold).HasColumnName("pass_threshold").HasPrecision(5, 2);
            e.Property(x => x.WarnThreshold).HasColumnName("warn_threshold").HasPrecision(5, 2);
            e.Property(x => x.MinSecurityScore).HasColumnName("min_security_score").HasPrecision(5, 2);
            e.Property(x => x.SlaP95Ms).HasColumnName("sla_p95_ms");
            e.Property(x => x.SlaP50Ms).HasColumnName("sla_p50_ms");
            e.Property(x => x.TargetRps).HasColumnName("target_rps");
            e.Property(x => x.WeightPerf).HasColumnName("weight_perf").HasPrecision(6, 4);
            e.Property(x => x.WeightRel).HasColumnName("weight_rel").HasPrecision(6, 4);
            e.Property(x => x.WeightScal).HasColumnName("weight_scal").HasPrecision(6, 4);
            e.Property(x => x.WeightFunc).HasColumnName("weight_func").HasPrecision(6, 4);
            e.Property(x => x.WeightSec).HasColumnName("weight_sec").HasPrecision(6, 4);
            e.Property(x => x.WeightComp).HasColumnName("weight_comp").HasPrecision(6, 4);
            e.Property(x => x.WeightDoc).HasColumnName("weight_doc").HasPrecision(6, 4);
            e.Property(x => x.WeightPort).HasColumnName("weight_port").HasPrecision(6, 4);
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        });

        model.Entity<AssessmentCriterion>(e =>
        {
            e.ToTable("assessment_criteria");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasColumnName("key").HasMaxLength(64);
            e.Property(x => x.Visible).HasColumnName("visible");
            e.Property(x => x.Weight).HasColumnName("weight").HasPrecision(6, 4);
        });

        model.Entity<TargetAuth>(e =>
        {
            e.ToTable("target_auth");
            e.HasKey(x => x.Id);
            e.Property(x => x.ProjectId).HasColumnName("project_id");
            e.HasIndex(x => x.ProjectId).IsUnique();
            e.Property(x => x.Username).HasMaxLength(255);
            e.Property(x => x.PasswordProtected).HasColumnName("password_protected");
            e.Property(x => x.StaticTokenProtected).HasColumnName("static_token_protected");
            e.Property(x => x.LoginPath).HasColumnName("login_path").HasMaxLength(512);
            e.Property(x => x.UsernameField).HasColumnName("username_field").HasMaxLength(64);
            e.Property(x => x.PasswordField).HasColumnName("password_field").HasMaxLength(64);
            e.Property(x => x.TokenField).HasColumnName("token_field").HasMaxLength(64);
            e.Property(x => x.TokenHeader).HasColumnName("token_header").HasMaxLength(64);
            e.Property(x => x.TokenScheme).HasColumnName("token_scheme").HasMaxLength(32);
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        });

        model.Entity<AssessmentRun>(e =>
        {
            e.ToTable("assessment_runs");
            e.HasKey(x => x.Id);
            e.Property(x => x.ProjectId).HasColumnName("project_id");
            e.Property(x => x.Status).HasMaxLength(32);
            e.Property(x => x.ThresholdSource).HasColumnName("threshold_source").HasMaxLength(16);
            e.Property(x => x.GateStatus).HasColumnName("gate_status").HasMaxLength(16);
            e.Property(x => x.Verdict).HasMaxLength(16);
            e.Property(x => x.GateReason).HasColumnName("gate_reason").HasMaxLength(64);
            e.Property(x => x.BuildResult).HasColumnName("build_result").HasMaxLength(16);
            e.Property(x => x.SubScoresJson).HasColumnName("sub_scores").HasColumnType("jsonb");
            e.Property(x => x.WarningsJson).HasColumnName("warnings").HasColumnType("jsonb");
            e.Property(x => x.NotMeasuredJson).HasColumnName("not_measured").HasColumnType("jsonb");
            e.Property(x => x.EndpointsJson).HasColumnName("endpoints").HasColumnType("jsonb");
            e.Property(x => x.Trigger).HasMaxLength(32);
            e.Property(x => x.StartedBy).HasColumnName("started_by").HasMaxLength(255);
            e.Property(x => x.FailOnWarn).HasColumnName("fail_on_warn");
            e.Property(x => x.ThresholdIsDefault).HasColumnName("threshold_is_default");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.FinishedAt).HasColumnName("finished_at");
            e.Property(x => x.ResponseLog).HasColumnName("response_log");
            e.HasIndex(x => x.ProjectId);
        });

        model.Entity<UserProfile>(e =>
        {
            e.ToTable("user_profiles");
            e.HasKey(x => x.Username);
            e.Property(x => x.Username).HasColumnName("username").HasMaxLength(255);
            e.Property(x => x.FullNameRu).HasColumnName("full_name_ru").HasMaxLength(255);
            e.Property(x => x.FullNameKz).HasColumnName("full_name_kz").HasMaxLength(255);
            e.Property(x => x.ShortNameRu).HasColumnName("short_name_ru").HasMaxLength(255);
            e.Property(x => x.ShortNameKz).HasColumnName("short_name_kz").HasMaxLength(255);
        });

        model.Entity<ResponseLog>(e =>
        {
            e.ToTable("response_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.ProjectId).HasColumnName("project_id");
            e.Property(x => x.RunId).HasColumnName("run_id");
            e.Property(x => x.Message).HasColumnName("message");
            e.Property(x => x.Body).HasColumnName("body");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.HasIndex(x => x.ProjectId);
        });

        model.Entity<QualityScoreProfile>(e =>
        {
            e.ToTable("quality_score_profiles");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(255).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.WeightPerf).HasColumnName("weight_perf").HasPrecision(6, 4);
            e.Property(x => x.WeightRel).HasColumnName("weight_rel").HasPrecision(6, 4);
            e.Property(x => x.WeightScal).HasColumnName("weight_scal").HasPrecision(6, 4);
            e.Property(x => x.WeightFunc).HasColumnName("weight_func").HasPrecision(6, 4);
            e.Property(x => x.WeightSec).HasColumnName("weight_sec").HasPrecision(6, 4);
            e.Property(x => x.WeightComp).HasColumnName("weight_comp").HasPrecision(6, 4);
            e.Property(x => x.WeightDoc).HasColumnName("weight_doc").HasPrecision(6, 4);
            e.Property(x => x.WeightPort).HasColumnName("weight_port").HasPrecision(6, 4);
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        });

        model.Entity<QualityThresholdProfile>(e =>
        {
            e.ToTable("quality_threshold_profiles");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(255).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.PassThreshold).HasColumnName("pass_threshold").HasPrecision(5, 2);
            e.Property(x => x.WarnThreshold).HasColumnName("warn_threshold").HasPrecision(5, 2);
            e.Property(x => x.MinSecurityScore).HasColumnName("min_security_score").HasPrecision(5, 2);
            e.Property(x => x.SlaP95Ms).HasColumnName("sla_p95_ms");
            e.Property(x => x.SlaP50Ms).HasColumnName("sla_p50_ms");
            e.Property(x => x.TargetRps).HasColumnName("target_rps");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        });

        // SQL-скрипт создаёт колонки в нижнем регистре (name, url). Без этого EF шлёт "Name".
        foreach (var entity in model.Model.GetEntityTypes())
        {
            var table = StoreObjectIdentifier.Create(entity, StoreObjectType.Table);
            if (table is null) continue;
            foreach (var property in entity.GetProperties())
            {
                var column = property.GetColumnName(table.Value);
                if (column is not null && column.Any(char.IsUpper))
                    property.SetColumnName(column.ToLowerInvariant());
            }
        }
    }
}
