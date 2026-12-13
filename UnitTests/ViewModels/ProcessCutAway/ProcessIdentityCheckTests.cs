using CAP.Avalonia.ViewModels.Process.CutAway;
using Shouldly;
using Xunit;

namespace UnitTests.ViewModels.ProcessCutAway;

/// <summary>Which edits turn a process into a different one, with the same 5 nm tolerance as PDK compatibility.</summary>
public class ProcessIdentityCheckTests
{
    private static readonly ProcessIdentity Loaded = new("Si3N4", 300, "SiO2");

    [Theory]
    [InlineData("Si3N4", 304.0, "SiO2", new string[0])]
    [InlineData("si3n4 ", 296.0, "sio2", new string[0])]
    [InlineData("Si3N4", 306.0, "SiO2", new[] { "CoreThicknessNm" })]
    [InlineData("Si", 300.0, "Air", new[] { "CoreMaterial", "CladdingMaterial" })]
    public void ChangedValues(string core, double thickness, string cladding, string[] expected) =>
        ProcessIdentityCheck.ChangedValues(Loaded, new ProcessIdentity(core, thickness, cladding)).ShouldBe(expected);

    [Fact]
    public void ClearingTheThickness_IsAChange() =>
        ProcessIdentityCheck.ChangedValues(Loaded, Loaded with { CoreThicknessNm = null }).ShouldBe(new[] { "CoreThicknessNm" });
}
