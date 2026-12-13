using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Library;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using Shouldly;
using Xunit;
using Avalonia.Headless.XUnit;

namespace UnitTests.Components.AddCustomComponent;

/// <summary>Recovery stays scoped to one owned, code-backed pin-bounds failure.</summary>
[Collection("LocalizationSingleton")]
public sealed class PdkRecoveryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lunima-recovery-" + Guid.NewGuid().ToString("N"));
    private UserPdkStore Store => new(_root, new PdkJsonSaver(), new PdkLoader());

    /// <summary>Unsafe and unsupported inputs never become recovery targets.</summary>
    [Theory]
    [InlineData("valid")]
    [InlineData("no-code")]
    [InlineData("two-invalid")]
    [InlineData("duplicate-name")]
    [InlineData("no-process")]
    [InlineData("other-error")]
    [InlineData("malformed")]
    [InlineData("outside-root")]
    public void UnsupportedFiles_AreNotOffered(string scenario)
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "fixture.json");
        var draft = Draft();
        if (scenario == "valid") draft.Components[0].WidthMicrometers = 20;
        if (scenario == "no-code") draft.Components[0].RawCode = null;
        if (scenario == "two-invalid") draft.Components.Add(Component("second"));
        if (scenario == "duplicate-name") draft.Components.Add(Component("guide"));
        if (scenario == "no-process") draft.Process = null;
        if (scenario == "other-error") draft.Components[0].HeightMicrometers = -1;
        if (scenario == "outside-root")
        {
            Directory.CreateDirectory(Path.Combine(_root, "external"));
            path = Path.Combine(_root, "external", "fixture.json");
        }
        new PdkJsonSaver().SaveToFile(draft, path);
        if (scenario == "malformed") File.WriteAllText(path, "{");
        var before = File.ReadAllBytes(path);
        Store.GetComponentRecovery(path).ShouldBeNull();
        File.ReadAllBytes(path).ShouldBe(before);
    }

    /// <summary>Same-named components in other files keep their code and identity.</summary>
    [Fact]
    public void RecoveryTargets_KeepExactFileIdentity()
    {
        Directory.CreateDirectory(_root);
        var first = Path.Combine(_root, "first.json");
        var second = Path.Combine(_root, "second.json");
        new PdkJsonSaver().SaveToFile(Draft(), first);
        var other = Draft();
        other.Components[0].RawCode = "other original code";
        new PdkJsonSaver().SaveToFile(other, second);
        Store.GetComponentRecovery(first).ShouldNotBeNull().Pdk.FilePath.ShouldBe(first);
        var recovered = Store.GetComponentRecovery(second).ShouldNotBeNull();
        recovered.Pdk.FilePath.ShouldBe(second);
        recovered.Component.RawCode.ShouldBe("other original code");
        Store.ListCustomPdks().ShouldBeEmpty();
    }

    /// <summary>Every shipped language has compact recovery copy and precise units.</summary>
    [AvaloniaTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("ja")]
    [InlineData("zh-Hans")]
    public void RecoveryCopy_IsLocalized(string language)
    {
        var loc = LocalizationService.Instance;
        var previous = loc.ActiveLanguageCode;
        try
        {
            loc.SetLanguage(language);
            foreach (var key in new[] { "Entry", "Hidden", "OpenEditor", "Bounds", "KeepIdentity" })
                loc.Translate("PdkRecovery." + key).ShouldNotBe("PdkRecovery." + key);
            var vm = new PdkRecoveryViewModel(new(new("Fixture", "fixture.json", null), Component("guide"),
                new[] { new PdkPinBoundsFailure("b0", "X", 20, 0.5) }), () => Task.CompletedTask);
            vm.Reason.ShouldContain("20 µm");
            vm.Reason.ShouldContain("[0, 0.5] µm");
        }
        finally { loc.SetLanguage(previous); }
    }

    private static PdkDraft Draft() => new()
    {
        Name = "Fixture", Backend = "gdsfactory", Process = new() { Name = "Lab" },
        Components = new() { Component("guide") }
    };

    private static PdkComponentDraft Component(string name) => new()
    {
        Name = name, WidthMicrometers = 0.5, HeightMicrometers = 0.5,
        RawCode = "original code", RawCodeBackend = "gdsfactory",
        Pins = new() { new() { Name = "b0", OffsetXMicrometers = 20 } }
    };

    /// <summary>Deletes only this fixture's temporary files.</summary>
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
}
