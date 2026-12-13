using CAP_Core.Update;
using Shouldly;

namespace UnitTests.Update;

public class SemanticVersionPrereleaseTests
{
    [Theory]
    [InlineData("0.24.0-dev.3", "0.23.0")]
    [InlineData("0.24.0", "0.24.0-dev.9")]
    [InlineData("0.24.0-dev.10", "0.24.0-dev.9")]
    [InlineData("0.25.0-dev.1", "0.24.0")]
    [InlineData("0.24.1", "0.24.0-dev.99")]
    [InlineData("1.0.0-dev.1", "0.99.99")]
    [InlineData("1.0.0-dev.a", "1.0.0-dev.1")]
    [InlineData("1.0.0-dev.1.1", "1.0.0-dev.1")]
    public void Ordering_FollowsSemVerPrecedence(string higher, string lower)
    {
        var a = SemanticVersion.Parse(higher);
        var b = SemanticVersion.Parse(lower);

        (a > b).ShouldBeTrue();
        (b < a).ShouldBeTrue();
        a.CompareTo(b).ShouldBePositive();
        b.CompareTo(a).ShouldBeNegative();
    }

    [Fact]
    public void Parse_KeepsPreReleaseLabel_AndDropsBuildMetadata()
    {
        var version = SemanticVersion.Parse("v0.25.0-dev.12+0123abcd");

        version.Major.ShouldBe(0);
        version.Minor.ShouldBe(25);
        version.Patch.ShouldBe(0);
        version.PreRelease.ShouldBe("dev.12");
        version.IsPrerelease.ShouldBeTrue();
        version.ToString().ShouldBe("0.25.0-dev.12");
    }

    [Fact]
    public void ReleaseVersion_HasNoPreReleaseLabel()
    {
        var version = SemanticVersion.Parse("0.24.0+abc");

        version.IsPrerelease.ShouldBeFalse();
        version.ToString().ShouldBe("0.24.0");
    }

    [Fact]
    public void EqualPreReleases_AreEqual_AndDifferFromTheRelease()
    {
        SemanticVersion.Parse("1.2.3-dev.4").ShouldBe(SemanticVersion.Parse("v1.2.3-dev.4"));
        SemanticVersion.Parse("1.2.3-dev.4").GetHashCode()
            .ShouldBe(SemanticVersion.Parse("1.2.3-dev.4").GetHashCode());
        SemanticVersion.Parse("1.2.3-dev.4").Equals(SemanticVersion.Parse("1.2.3")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3-dev..1")]
    [InlineData("1.2.3-dev.01")]
    [InlineData("1.2.3-dev_1")]
    public void InvalidLabels_AreRejected(string text)
    {
        SemanticVersion.TryParse(text, out var result).ShouldBeFalse();
        result.ShouldBeNull();
    }

    [Fact]
    public void ToString_RoundTripsThroughParse_ForPersistedSkippedVersions()
    {
        var original = new SemanticVersion(0, 25, 0, "dev.7");

        SemanticVersion.Parse(original.ToString()).ShouldBe(original);
    }
}
