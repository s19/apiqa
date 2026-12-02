using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace APIQA.Infrastructure.Monitoring;

public static class TelemetryConfiguration
{
    public static IServiceCollection AddAPIQATelemetry(this IServiceCollection services, IConfiguration cfg)
    {
        var otlp = cfg["OpenTelemetry:OtlpEndpoint"] ?? "http://jaeger:4317";
        services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService("APIQA.API"))
            .WithTracing(t => t
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddOtlpExporter(o => o.Endpoint = new Uri(otlp)))
            .WithMetrics(m => m
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddPrometheusExporter());
        return services;
    }
}
