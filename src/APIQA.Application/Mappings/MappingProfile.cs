using APIQA.Application.DTOs;
using APIQA.Application.Services;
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
            .ForCtorParam("SecondBaseUrl", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.SecondBaseUrl) ? null : p.SecondBaseUrl))
            .ForCtorParam("OpenApiUrl", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.OpenApiUrl) ? null : p.OpenApiUrl))
            .ForCtorParam("EndpointCount", o => o.MapFrom(p => p.ApiEndpoints.Count))
            .ForCtorParam("HasGateConfig", o => o.MapFrom(p => p.GateConfig != null))
            .ForCtorParam("QualityScoreId", o => o.MapFrom(p => p.QualityScoreId))
            .ForCtorParam("QualityThresholdId", o => o.MapFrom(p => p.QualityThresholdId))
            .ForCtorParam("SourceLocation", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.SourceLocation) ? null : p.SourceLocation))
            .ForCtorParam("LocalSourcePath", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.LocalSourcePath) ? null : p.LocalSourcePath))
            .ForCtorParam("SshLinuxCommand", o => o.MapFrom(p => SshMeasureCommands.EffectiveLinux(p.SshLinuxCommand)))
            .ForCtorParam("SshWindowsCommand", o => o.MapFrom(p => SshMeasureCommands.EffectiveWindows(p.SshWindowsCommand)))
            .ForCtorParam("TargetServer", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.TargetServer) ? null : p.TargetServer))
            .ForCtorParam("ServerMemory", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.ServerMemory) ? null : p.ServerMemory))
            .ForCtorParam("ServerRam", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.ServerRam) ? null : p.ServerRam))
            .ForCtorParam("ServerOs", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.ServerOs) ? null : p.ServerOs))
            .ForCtorParam("TestIin", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.TestIin) ? null : p.TestIin))
            .ForCtorParam("SshHost", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.SshHost) ? null : p.SshHost))
            .ForCtorParam("SshUsername", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.SshUsername) ? null : p.SshUsername))
            .ForCtorParam("HasSshPassword", o => o.MapFrom(p => !string.IsNullOrEmpty(p.SshPasswordProtected)))
            .ForCtorParam("GitlabUsername", o => o.MapFrom(p => string.IsNullOrWhiteSpace(p.GitlabUsername) ? null : p.GitlabUsername))
            .ForCtorParam("HasGitlabPassword", o => o.MapFrom(p => !string.IsNullOrEmpty(p.GitlabPasswordProtected)));

        CreateMap<ApiEndpoint, ApiEndpointDto>()
            .ForCtorParam("EffectiveUrl", o => o.MapFrom(e => e.Url));

        CreateMap<ZapAlert, ZapAlertDto>()
            .ForCtorParam("Risk", o => o.MapFrom(a => a.RiskLevel.ToString()))
            .ForCtorParam("RiskCode", o => o.MapFrom(a => a.RiskCode))
            .ForCtorParam("Confidence", o => o.MapFrom(a => a.Confidence.ToString()));
    }
}
