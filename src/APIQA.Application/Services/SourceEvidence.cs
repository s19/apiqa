using APIQA.Application.Interfaces;

namespace APIQA.Application.Services;

/// <summary>
/// Доли, которые берутся из исходников. Правило одно для всех инструментов:
/// нет данных для сравнения или каталог не проверялся — null (доля не входит в балл);
/// инструмент не включён или не завершился — 0, а прогон получает INCOMPLETE.
/// </summary>
public record SourceEvidence(
    double? OpenApiCompliance,
    double? BackwardCompatibility,
    int? SecretCount,
    int? FilesChecked,
    bool SecretsCheckFailed,
    double? Changelog,
    double? Readme,
    double? Adaptability,
    double? Installability,
    double? Replaceability)
{
    /// <param name="source">Ответ source-tools или null.</param>
    /// <param name="expected">Каталог исходников задан, то есть проверка была включена.</param>
    public static SourceEvidence From(SourceToolsResult? source, bool expected)
    {
        if (source is null)
            return expected
                ? new SourceEvidence(0, 0, null, null, true, 0, 0, 0, 0, 0)
                : new SourceEvidence(null, null, null, null, false, null, null, null, null, null);

        return new SourceEvidence(
            source.SpectralRan ? source.OpenApiCompliance : 0,
            source.OasdiffRan ? source.BackwardCompatibility : source.OasdiffFailed ? 0 : null,
            source.SemgrepRan ? source.SecretCount : null,
            source.SemgrepRan ? source.FilesChecked : null,
            !source.SemgrepRan,
            source.Changelog,
            source.Readme,
            source.AdaptabilityChecked ? source.Adaptability : null,
            source.InstallabilityChecked ? source.Installability : null,
            source.ConfigChecked ? source.Replaceability : null);
    }
}
