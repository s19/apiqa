namespace APIQA.Domain.Entities;

public static class RunStatuses
{
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Completed = "completed";
    public const string Incompleted = "incompleted";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";
}

public class AssessmentRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public string Status { get; set; } = RunStatuses.Queued;
    public int Progress { get; set; }
    public double? Score { get; set; }
    public double Threshold { get; set; } = QualityGateConfig.DefaultPass;
    public bool ThresholdIsDefault { get; set; } = true;
    public string ThresholdSource { get; set; } = "default";
    public string? GateStatus { get; set; }
    public string? Verdict { get; set; }
    public string? GateReason { get; set; }
    public string? BuildResult { get; set; }
    public bool Passed { get; set; }
    public string? SubScoresJson { get; set; }
    public string? WarningsJson { get; set; }
    public string? NotMeasuredJson { get; set; }
    public string? EndpointsJson { get; set; }
    public string Trigger { get; set; } = "manually";
    public string? StartedBy { get; set; }
    public bool FailOnWarn { get; set; } = true;
    public string? Error { get; set; }
    public string? ResponseLog { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    public Project? Project { get; set; }
}
