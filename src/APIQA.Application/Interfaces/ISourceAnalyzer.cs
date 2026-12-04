namespace APIQA.Application.Interfaces;

public record SourceChange(string? Method, string? Path, string? Text);
public record SourceSecret(string? File, int? Line);

public record SourceToolsResult(
    bool SpectralRan,
    double OpenApiCompliance,
    int SpectralErrors,
    int SpectralWarnings,
    bool OasdiffRan,
    double BackwardCompatibility,
    int BreakingChanges,
    IReadOnlyList<SourceChange> Changes,
    bool SemgrepRan,
    int SecretCount,
    int FilesChecked,
    IReadOnlyList<SourceSecret> Secrets,
    double Changelog,
    double Readme,
    IReadOnlyList<string> Warnings);

public interface ISourceAnalyzer
{
    Task<SourceToolsResult> AnalyzeAsync(string source, string? openApiUrl, CancellationToken ct = default);
}
