using APIQA.Application.Interfaces;
using APIQA.Infrastructure.Background;
using APIQA.Infrastructure.ExternalServices;
using APIQA.Infrastructure.Monitoring;
using APIQA.Infrastructure.Persistence;
using APIQA.Infrastructure.Persistence.Repositories;
using APIQA.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace APIQA.Infrastructure.Configuration;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration cfg)
    {
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        var cs = cfg.GetConnectionString("Default")
                 ?? "Host=localhost;Database=apiqa;Username=postgres;Password=postgres";
        services.AddDbContext<APIQADbContext>(o =>
            o.UseNpgsql(cs, npg => npg.EnableRetryOnFailure()));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IProjectRepository, ProjectRepository>();
        services.AddScoped<IApiEndpointRepository, ApiEndpointRepository>();
        services.AddScoped<IQualityResultRepository, QualityResultRepository>();
        services.AddScoped<ISecurityScanRepository, SecurityScanRepository>();
        services.AddScoped<ISecurityScanner, OwaspZapService>();
        services.AddHttpClient("probe", c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient("k6", c => c.Timeout = TimeSpan.FromSeconds(160));
        services.AddHttpClient("source-tools", c => c.Timeout = Timeout.InfiniteTimeSpan);
        services.AddScoped<IAssessmentRunRepository, AssessmentRunRepository>();
        services.AddScoped<IResponseLogRepository, ResponseLogRepository>();
        services.AddScoped<IUserProfileRepository, UserProfileRepository>();
        services.AddScoped<ITargetAuthRepository, TargetAuthRepository>();
        services.AddScoped<ITargetLoginClient, TargetLoginClient>();
        services.AddScoped<ISecretProtector, DataProtectionSecretProtector>();
        services.AddHostedService<AssessmentRunWorker>();
        services.AddScoped<IOpenApiDiscovery, OpenApiDiscoveryService>();
        services.AddScoped<IEndpointProbe, EndpointProbeService>();
        services.AddScoped<ILoadTester, GrafanaK6Service>();
        services.AddScoped<IHostResourceProbe, SshHostResourceProbe>();
        services.AddScoped<ISourceAnalyzer, SourceToolsService>();
        services.AddScoped<IMetricsCollector, PrometheusMetricsCollector>();
        services.AddScoped<IReportStorageService, FileServiceReportStorage>();
        services.AddAPIQATelemetry(cfg);
        return services;
    }
}
