namespace APIQA.Application.Interfaces;

public record SourceChange(string? Method, string? Path, string? Text);
public record SourceSecret(string? File, int? Line);
public record ImagePin(string? Name, bool Ok);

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
    IReadOnlyList<string> Warnings,
    bool ConfigChecked = false,
    double Replaceability = 0,
    bool InstallabilityChecked = false,
    double Installability = 0,
    bool AdaptabilityChecked = false,
    double Adaptability = 0,
    IReadOnlyList<ImagePin>? Images = null,
    IReadOnlyDictionary<string, bool>? ReplaceabilityChecks = null,
    bool OasdiffFailed = false);

public interface ISourceAnalyzer
{
    Task<SourceToolsResult> AnalyzeAsync(string source, string? openApiUrl, string? username, string? password, CancellationToken ct = default, string? localSource = null);
}
