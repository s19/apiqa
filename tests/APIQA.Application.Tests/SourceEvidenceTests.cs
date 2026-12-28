using APIQA.Application.Interfaces;
using APIQA.Application.Services;
using Xunit;

namespace APIQA.Application.Tests;

public class SourceEvidenceTests
{
    private static SourceToolsResult Healthy() => new(
        true, 0.9, 0, 1, true, 1, 0, [], true, 0, 100, [], 1, 1, [],
        ConfigChecked: true, Replaceability: 1, InstallabilityChecked: true, Installability: 1,
        AdaptabilityChecked: true, Adaptability: 0.75);

    [Fact]
    public void Completed_tools_keep_their_values()
    {
        var e = SourceEvidence.From(Healthy(), true);
        Assert.Equal(0.9, e.OpenApiCompliance);
        Assert.Equal(1, e.BackwardCompatibility);
        Assert.Equal(0, e.SecretCount);
        Assert.False(e.SecretsCheckFailed);
    }

    [Fact]
    public void Failed_tool_scores_zero()
    {
        var e = SourceEvidence.From(Healthy() with { SpectralRan = false, OasdiffRan = false, OasdiffFailed = true, SemgrepRan = false }, true);
        Assert.Equal(0, e.OpenApiCompliance);
        Assert.Equal(0, e.BackwardCompatibility);
        Assert.True(e.SecretsCheckFailed);
        Assert.Null(e.SecretCount);
    }

    [Fact]
    public void No_previous_specification_is_excluded_not_zero()
    {
        Assert.Null(SourceEvidence.From(Healthy() with { OasdiffRan = false }, true).BackwardCompatibility);
    }

    [Fact]
    public void Unavailable_source_tools_differ_from_a_project_without_sources()
    {
        var failed = SourceEvidence.From(null, true);
        Assert.Equal(0, failed.OpenApiCompliance);
        Assert.Equal(0, failed.Installability);
        Assert.True(failed.SecretsCheckFailed);
        var absent = SourceEvidence.From(null, false);
        Assert.Null(absent.OpenApiCompliance);
        Assert.Null(absent.Installability);
        Assert.False(absent.SecretsCheckFailed);
    }
}
