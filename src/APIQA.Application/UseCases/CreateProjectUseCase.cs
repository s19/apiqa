using APIQA.Application.DTOs;
using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using APIQA.Domain.Exceptions;
using AutoMapper;

namespace APIQA.Application.UseCases;

public class CreateProjectUseCase
{
    private readonly IProjectRepository _projects;
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly ISecretProtector _secrets;

    public CreateProjectUseCase(IProjectRepository projects, IUnitOfWork uow, IMapper mapper, ISecretProtector secrets)
    {
        _projects = projects;
        _uow = uow;
        _mapper = mapper;
        _secrets = secrets;
    }

    public async Task<ProjectDto> ExecuteAsync(CreateProjectRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            throw new ValidationException("name обязателен");
        var name = req.Name.Trim();
        if (await _projects.NameExistsAsync(name, null, ct))
            throw new ValidationException("Название проекта должно быть уникальным.");

        var project = new Project
        {
            Name = name,
            Description = req.Description ?? "",
            Environment = req.Environment ?? "",
            Team = req.Team ?? "",
            BaseUrl = req.BaseUrl ?? "",
            SecondBaseUrl = req.SecondBaseUrl ?? "",
            AllowHttp = req.AllowHttp,
            OpenApiUrl = req.OpenApiUrl ?? "",
            SourceLocation = req.SourceLocation ?? "",
            LocalSourcePath = req.LocalSourcePath ?? "",
            GitlabUsername = req.GitlabUsername?.Trim() ?? "",
            GitlabPasswordProtected = _secrets.Protect(req.GitlabPassword),
            SshHost = req.SshHost?.Trim() ?? "",
            SshUsername = req.SshUsername?.Trim() ?? "",
            SshPasswordProtected = _secrets.Protect(req.SshPassword),
            TargetServer = req.TargetServer?.Trim() ?? "",
            ServerMemory = req.ServerMemory?.Trim() ?? "",
            ServerRam = req.ServerRam?.Trim() ?? "",
            ServerOs = req.ServerOs?.Trim() ?? "",
            TestIin = req.TestIin?.Trim() ?? "",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        if (req.PassThreshold is double pass)
        {
            var cfg = QualityGateConfig.Defaults(project.Id);
            cfg.PassThreshold = pass;
            cfg.WarnThreshold = QualityGateConfig.DefaultWarnFor(pass);
            cfg.EnsureValid();
            project.GateConfig = cfg;
        }
        await _projects.AddAsync(project, ct);
        await _uow.SaveChangesAsync(ct);
        return _mapper.Map<ProjectDto>(project);
    }
}
