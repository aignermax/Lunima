using CAP_Core.Update;
using Shouldly;

namespace UnitTests.Update;

public class InstalledVersionTests
{
    [Fact]
    public void PreviewBuild_KeepsItsPreReleaseLabel()
    {
        InstalledVersion.Resolve("0.25.0-dev.12+0123abcd", new Version(0, 25, 0, 0))
            .ToString().ShouldBe("0.25.0-dev.12");
    }

    [Fact]
    public void StableBuild_WithSourceRevision_IsTheRelease()
    {
        InstalledVersion.Resolve("0.24.0+0123abcd", new Version(0, 24, 0, 0)).ToString().ShouldBe("0.24.0");
    }

    [Theory]
    [InlineData("17.12.0-release-24508+abc")] // a test host's unrelated informational string
    [InlineData(null)]
    [InlineData("not a version")]
    public void UnrelatedOrMissingInformationalVersion_FallsBackToTheAssemblyVersion(string? informational)
    {
        InstalledVersion.Resolve(informational, new Version(15, 0, 0, 0)).ToString().ShouldBe("15.0.0");
    }

    [Fact]
    public void NoVersionAtAll_IsUnknown()
    {
        InstalledVersion.Resolve(null, null).ShouldBe(InstalledVersion.Unknown);
    }
}
