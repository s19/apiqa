using APIQA.Domain.Exceptions;

namespace APIQA.Domain.Entities;

public class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Environment { get; set; } = "";
    public string Team { get; set; } = "";
    public string BaseUrl { get; set; } = "";
    public string SecondBaseUrl { get; set; } = "";
    public bool AllowHttp { get; set; }
    public string OpenApiUrl { get; set; } = "";
    public string SourceLocation { get; set; } = "";
    public string LocalSourcePath { get; set; } = "";
    public string GitlabUsername { get; set; } = "";
    public string GitlabPasswordProtected { get; set; } = "";
    public string SshHost { get; set; } = "";
    public string SshUsername { get; set; } = "";
    public string SshPasswordProtected { get; set; } = "";
    public string SshLinuxCommand { get; set; } = "";
    public string SshWindowsCommand { get; set; } = "";
    public string TargetServer { get; set; } = "";
    public string ServerMemory { get; set; } = "";
    public string ServerRam { get; set; } = "";
    public string ServerOs { get; set; } = "";
    public string TestIin { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public Guid? QualityScoreId { get; set; }
    public Guid? QualityThresholdId { get; set; }

    public List<ApiEndpoint> ApiEndpoints { get; set; } = new();
    public QualityGateConfig? GateConfig { get; set; }
    public QualityScoreProfile? QualityScore { get; set; }
    public QualityThresholdProfile? QualityThreshold { get; set; }
    public TargetAuth? TargetAuth { get; set; }
    public List<AssessmentRun> Runs { get; set; } = new();

    public void Rename(string name, string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ValidationException("Название проекта обязательно.");
        Name = name.Trim();
        if (description is not null)
            Description = description;
        UpdatedAt = DateTime.UtcNow;
    }
}
