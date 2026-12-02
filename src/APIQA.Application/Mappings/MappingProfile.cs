using APIQA.Application.DTOs;
using APIQA.Domain.Entities;
using APIQA.Domain.ValueObjects;
using AutoMapper;

namespace APIQA.Application.Mappings;

public class MappingProfile : Profile
{
    public MappingProfile()
    {
        CreateMap<Project, ProjectDto>()
            .ForCtorParam("Environment", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.Environment) ? null : p.Environment))
            .ForCtorParam("Team", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.Team) ? null : p.Team))
            .ForCtorParam("BaseUrl", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.BaseUrl) ? null : p.BaseUrl))
            .ForCtorParam("OpenApiUrl", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.OpenApiUrl) ? null : p.OpenApiUrl))
            .ForCtorParam("EndpointCount", o => o.MapFrom(p => p.ApiEndpoints.Count))
            .ForCtorParam("HasGateConfig", o => o.MapFrom(p => p.GateConfig != null))
            .ForCtorParam("QualityScoreId", o => o.MapFrom(p => p.QualityScoreId))
            .ForCtorParam("QualityThresholdId", o => o.MapFrom(p => p.QualityThresholdId))
            .ForCtorParam("SourceLocation", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.SourceLocation) ? null : p.SourceLocation));

        CreateMap<ApiEndpoint, ApiEndpointDto>()
            .ForCtorParam("EffectiveUrl", o => o.MapFrom(e => e.Url));

        CreateMap<ZapAlert, ZapAlertDto>()
            .ForCtorParam("Risk", o => o.MapFrom(a => a.RiskLevel.ToString()))
            .ForCtorParam("RiskCode", o => o.MapFrom(a => a.RiskCode))
            .ForCtorParam("Confidence", o => o.MapFrom(a => a.Confidence.ToString()));
    }
}
