using System.Numerics;
using System.Text.Json;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.Services.Solvers;
using CAP_Core.Solvers.Fdtd;
using CAP_DataAccess.Persistence.PIR;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.RunPlanning;

/// <summary>
/// Every stored S-matrix of an FDTD run carries its 2D/3D tag through conversion,
/// copies, serialisation and the user-PDK draft, so a 2D result is never shown as 3D.
/// </summary>
public class FdtdDimensionalityPersistenceTests
{
    private static FdtdSMatrixResult Result(bool is3D) => new()
    {
        Success = true,
        Is3D = is3D,
        Ports = new[] { "o1", "o2" },
        Wavelengths = new[] { 1.55 },
        Entries = new[] { new FdtdSEntry { Key = "o2@0,o1@0", Values = new[] { new Complex(0.9, 0) } } },
    };

    [Theory]
    [InlineData(false, "2D")]
    [InlineData(true, "3D")]
    public void Converter_TagsTheDataWithTheRunsDimensionality(bool is3D, string expected)
    {
        FdtdSMatrixConverter.ToComponentSMatrixData(Result(is3D), "FDTD Meep").Dimensionality.ShouldBe(expected);
    }

    [Fact]
    public void Tag_SurvivesCopyAndJsonRoundTrip()
    {
        var data = FdtdSMatrixConverter.ToComponentSMatrixData(Result(is3D: true), "FDTD Meep 3D");

        var reloaded = JsonSerializer.Deserialize<ComponentSMatrixData>(JsonSerializer.Serialize(data.Copy()))!;

        reloaded.Dimensionality.ShouldBe("3D");
        reloaded.SourceNote.ShouldBe("FDTD Meep 3D");
    }

    [Fact]
    public void Tag_IsCarriedIntoTheUserPdkDraft()
    {
        var data = FdtdSMatrixConverter.ToComponentSMatrixData(Result(is3D: false), "FDTD Meep 2D");

        var draft = FdtdSMatrixToDraftConverter.FromFdtd(data)!;
        var reloaded = JsonSerializer.Deserialize<CAP_DataAccess.Components.ComponentDraftMapper.DTOs.PdkSMatrixDraft>(
            JsonSerializer.Serialize(draft))!;

        reloaded.Dimensionality.ShouldBe("2D");
    }

    [Fact]
    public void FileWithoutTag_StillLoads()
    {
        var legacy = JsonSerializer.Deserialize<ComponentSMatrixData>("{\"SourceNote\":\"FDTD Meep 2D\",\"Wavelengths\":{}}")!;

        legacy.Dimensionality.ShouldBeNull();
        CAP_Core.Solvers.Fdtd.RunPlanning.FdtdDimensionalityTag.Resolve(legacy.Dimensionality, legacy.SourceNote)
            .ShouldBe("2D");
    }
}
