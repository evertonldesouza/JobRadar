using System.Net;
using JobRadar.Application.Common;

namespace JobRadar.Tests.Domain;

public sealed class ExternalUrlGuardTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-url")]
    [InlineData("ftp://jobs.example.com/123")]
    [InlineData("javascript:alert(1)")]
    [InlineData("http://boards.greenhouse.io/acme/jobs/123")]
    [InlineData("https://localhost/jobs/123")]
    [InlineData("https://127.0.0.1/jobs/123")]
    [InlineData("https://[::1]/jobs/123")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://10.0.0.5/jobs/1")]
    [InlineData("https://172.16.4.2/jobs/1")]
    [InlineData("https://192.168.1.20/jobs/1")]
    [InlineData("https://0.0.0.0/jobs/1")]
    [InlineData("https://user:secret@jobs.ashbyhq.com/acme/1")]
    public void Validate_RejectsUnsafeOrMalformedUrls(string? rawUrl)
    {
        var result = ExternalUrlGuard.Validate(rawUrl);

        Assert.False(result.IsValid);
        Assert.Null(result.CanonicalUri);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public void Validate_CanonicalizesTrackingParamsAndFragments_WhilePreservingJobIds()
    {
        var first = ExternalUrlGuard.Validate(
            "https://acme.gupy.io/job/987654?utm_source=linkedin&utm_medium=social#apply-now");
        var second = ExternalUrlGuard.Validate("https://acme.gupy.io/job/987654");

        Assert.True(first.IsValid);
        Assert.True(second.IsValid);
        Assert.Equal("https://acme.gupy.io/job/987654", first.CanonicalUri!.ToString());
        Assert.Equal(first.CanonicalUri, second.CanonicalUri);

        var greenhouseWithGhJid = ExternalUrlGuard.Validate(
            "https://careers.acme.com/openings?gh_jid=445566&utm_campaign=spring");
        Assert.True(greenhouseWithGhJid.IsValid);
        Assert.Equal("https://careers.acme.com/openings?gh_jid=445566", greenhouseWithGhJid.CanonicalUri!.ToString());
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.15.20.1", true)]
    [InlineData("172.31.255.1", true)]
    [InlineData("192.168.0.1", true)]
    [InlineData("169.254.169.254", true)]
    [InlineData("100.64.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fd00::1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("104.18.12.34", false)]
    public void IsForbiddenIp_BlocksLoopbackPrivateLinkLocalAndCgnat(string ip, bool expectedForbidden)
    {
        Assert.Equal(expectedForbidden, ExternalUrlGuard.IsForbiddenIp(IPAddress.Parse(ip)));
    }
}
