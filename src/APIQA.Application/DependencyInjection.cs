using APIQA.Application.Interfaces;
using APIQA.Application.Mappings;
using APIQA.Application.Services;
using APIQA.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace APIQA.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddAutoMapper(typeof(MappingProfile));
        services.AddScoped<IQualityScoreService, QualityScoreService>();
        services.AddSingleton<SecurityScoreCalculator>();
        services.AddScoped<ProjectService>();
        services.AddScoped<EndpointService>();
        services.AddScoped<CreateProjectUseCase>();
        services.AddScoped<AssessApiQualityUseCase>();
        services.AddScoped<EvaluateProjectUseCase>();
        services.AddScoped<RunSecurityScanUseCase>();
        services.AddSingleton<AssessmentRunQueue>();
        services.AddSingleton<RunCancellationRegistry>();
        services.AddScoped<AssessmentRunService>();
        return services;
    }
}
