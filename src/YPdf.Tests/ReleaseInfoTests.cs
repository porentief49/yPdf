using System.Reflection;
using YPdf.App.Services;

[assembly: AssemblyMetadata("ReleaseDate", "2026-12-12")]

namespace YPdf.Tests;

public class ReleaseInfoTests {
    [Theory]
    [InlineData(1, 0, 0, 0, "Version v1")]
    [InlineData(2, 1, 3, 0, "Version 2.1.3.0")]
    public void VersionTextPreservesReleaseAndNonReleaseVersions(int major, int minor, int build, int revision, string expected) {
        Assert.Equal(expected, ReleaseInfo.VersionText(new Version(major, minor, build, revision)));
    }

    [Fact]
    public void MissingVersionIsReported() {
        Assert.Equal("Version unavailable", ReleaseInfo.VersionText(null));
    }

    [Theory]
    [InlineData("2026-12-12", "Released 2026-12-12")]
    [InlineData(null, "Release date unavailable")]
    [InlineData("2026-02-30", "Release date unavailable")]
    [InlineData("12/12/2026", "Release date unavailable")]
    public void DateTextRequiresAValidIsoDate(string? input, string expected) {
        Assert.Equal(expected, ReleaseInfo.DateText(input));
    }

    [Fact]
    public void ReadsReleaseDateFromAssemblyMetadata() {
        Assert.Equal("2026-12-12", ReleaseInfo.GetReleaseDate(typeof(ReleaseInfoTests).Assembly));
    }
}
