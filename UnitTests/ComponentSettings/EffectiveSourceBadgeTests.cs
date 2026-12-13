using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.ComponentSettings;
using Shouldly;
using Xunit;

namespace UnitTests.ComponentSettings;

/// <summary>The S-matrix card's source chip: FDTD 2D/3D, imported data or the PDK default.</summary>
[Collection("LocalizationSingleton")]
public class EffectiveSourceBadgeTests
{
    public EffectiveSourceBadgeTests() => LocalizationService.Instance.SetLanguage(SupportedLanguage.English.Code);

    [Theory]
    [InlineData("2D", "FDTD Meep 2D", "FDTD 2D")]
    [InlineData("3D", "FDTD Tidy3D Cloud 3D", "FDTD 3D")]
    [InlineData(null, "FDTD Meep 3D", "FDTD 3D")]
    public void FdtdResults_NameTheirDimensionality(string? tag, string note, string expected)
    {
        var badge = EffectiveSourceBadge.Describe(tag, note);

        badge.Text.ShouldBe(expected);
        badge.IsUserData.ShouldBeTrue();
    }

    [Fact]
    public void OtherProvenance_IsImported()
    {
        var badge = EffectiveSourceBadge.Describe(null, "Lumerical .dat measurement");

        badge.Text.ShouldBe("Imported");
        badge.IsUserData.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void NoProvenance_IsThePdkDefault(string? note)
    {
        var badge = EffectiveSourceBadge.Describe(null, note);

        badge.Text.ShouldBe("PDK default");
        badge.IsUserData.ShouldBeFalse();
    }
}
