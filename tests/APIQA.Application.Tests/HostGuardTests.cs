using APIQA.Application.Options;
using APIQA.Application.Services;
using APIQA.Domain.Entities;
using APIQA.Domain.Exceptions;
using Xunit;

namespace APIQA.Application.Tests;

public class HostGuardTests
{
    private static readonly AssessmentOptions EmptyAllow = new();

    [Theory]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    [InlineData("http://169.254.1.1/")]
    public void Blocks_link_local(string url)
    {
        Assert.Throws<PipelineException>(() => HostGuard.EnsureAllowed(url, EmptyAllow));
    }

    [Fact]
    public void AllowedHosts_rejects_unknown()
    {
        var opt = new AssessmentOptions { AllowedHosts = ["api.example.test"] };
        Assert.Throws<PipelineException>(() => HostGuard.EnsureAllowed("https://other.test/v1", opt));
    }

    [Fact]
    public void AllowedHosts_empty_allows_public()
    {
        HostGuard.EnsureAllowed("https://example.com/swagger.json", EmptyAllow);
    }

    [Fact]
    public void DefaultWarnFor_follows_spec()
    {
        Assert.Equal(70, QualityGateConfig.DefaultWarnFor(85));
        Assert.Equal(69, QualityGateConfig.DefaultWarnFor(70));
        Assert.Equal(70, QualityGateConfig.DefaultWarnFor(90));
    }
}
