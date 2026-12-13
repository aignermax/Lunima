using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using Shouldly;
using Xunit;

namespace UnitTests.Components.AddCustomComponent;

/// <summary>
/// A save must never leave a PDK file the library refuses to load, and a component that
/// an older version stored invalid must be repairable by saving a corrected version.
/// </summary>
public class UserPdkStoreValidationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lunima-userpdk-validation-" + Guid.NewGuid().ToString("N"));
    private readonly PdkJsonSaver _saver = new();

    private UserPdkStore CreateStore() => new(_root, _saver, new PdkLoader());

    /// <summary>A straight guide whose output pin sits at <paramref name="outputX"/>.</summary>
    private static PdkComponentDraft Straight(double widthUm, double outputX) => new()
    {
        Name = "my_component",
        NazcaFunction = "my_component",
        WidthMicrometers = widthUm,
        HeightMicrometers = 0.5,
        Pins = new List<PhysicalPinDraft>
        {
            new() { Name = "a0", OffsetXMicrometers = 0, OffsetYMicrometers = 0.25, AngleDegrees = 180 },
            new() { Name = "b0", OffsetXMicrometers = outputX, OffsetYMicrometers = 0.25, AngleDegrees = 0 },
        },
    };

    private string CreatePdkWith(PdkComponentDraft component)
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "my-components.json");
        // Written directly, bypassing the store, like a file an older version left behind.
        _saver.SaveToFile(new PdkDraft { Name = "my components", Components = new() { component } }, path);
        return path;
    }

    [Fact]
    public void AppendToExistingPdk_PinOutsideTheGeometry_IsRejectedAndTheFileIsUntouched()
    {
        var path = CreatePdkWith(Straight(widthUm: 20, outputX: 20));
        var before = File.ReadAllText(path);

        var error = Should.Throw<PdkValidationException>(
            () => CreateStore().AppendToExistingPdk(path, Straight(widthUm: 0.5, outputX: 20)));

        error.Message.ShouldContain("Pin 'b0' X=20 outside bounds");
        File.ReadAllText(path).ShouldBe(before);
        new PdkLoader().LoadFromFileForEditing(path).Components[0].WidthMicrometers.ShouldBe(20);
    }

    [Fact]
    public void AppendToExistingPdk_CorrectedVersion_RepairsAComponentStoredInvalid()
    {
        var path = CreatePdkWith(Straight(widthUm: 0.5, outputX: 20));
        Should.Throw<PdkValidationException>(() => new PdkLoader().LoadFromFileForEditing(path));

        CreateStore().AppendToExistingPdk(path, Straight(widthUm: 20, outputX: 20));

        var repaired = new PdkLoader().LoadFromFileForEditing(path);
        repaired.Components.ShouldHaveSingleItem().WidthMicrometers.ShouldBe(20);
    }

    [Fact]
    public void RemoveComponent_DeletesAComponentStoredInvalid()
    {
        var path = CreatePdkWith(Straight(widthUm: 0.5, outputX: 20));

        CreateStore().RemoveComponent(path, "my_component", backupFirst: false).ShouldBe(path);

        new PdkLoader().LoadFromFileUnvalidated(path).Components.ShouldBeEmpty();
    }

    [Fact]
    public void ValidationMessage_NamesEveryProblem()
    {
        var error = new PdkValidationException("lib", new[] { "first problem", "second problem" });

        error.Message.ShouldBe("PDK 'lib' has 2 validation error(s): first problem; second problem");
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void PinOutsideTheGeometry_MessageUsesInvariantNumbers_InAGermanCulture()
    {
        var path = CreatePdkWith(Straight(widthUm: 20, outputX: 20));
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var error = Should.Throw<PdkValidationException>(
                () => CreateStore().AppendToExistingPdk(path, Straight(widthUm: 0.5, outputX: 20)));

            error.Message.ShouldContain("X=20 outside bounds [0, 0.5] µm");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
