using Avalonia.Headless.XUnit;
using CAP_Core.DesignText;
using Shouldly;
using Xunit;
using static UnitTests.DesignText.DesignTextTestDesigns;

namespace UnitTests.DesignText;

/// <summary>
/// Every edit kind applied from text is exactly one undo step and one undo restores the design;
/// invalid text never touches the canvas.
/// </summary>
public class DesignTextApplierTests
{
    private const string Splitter = "mzi_splitter";
    private const string Coupler = "mzi_input_coupler";

    public static IEnumerable<object[]> EditKinds() => new[]
    {
        new object[] { "move" }, new object[] { "rotate" }, new object[] { "parameter" },
        new object[] { "add component" }, new object[] { "remove component" },
        new object[] { "add connection" }, new object[] { "remove connection" }, new object[] { "bend radius" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(EditKinds))]
    public async Task EditKind_IsOneUndoStep_AndUndoRestores(string kind)
    {
        var vm = await LoadExampleAsync();
        var applier = ApplierOf(vm);
        if (kind == "add connection")
            applier.Apply(DesignTextWriter.Write(WithoutFirstRoute(Document(vm)))).Applied.ShouldBeTrue();
        var before = Document(vm);
        var undoCount = vm.CommandManager.UndoCount;

        var result = applier.Apply(Edit(kind, before));

        result.Diagnostics.ShouldBeEmpty(string.Join("; ", result.Diagnostics.Select(d => d.MessageKey + " " + string.Join(",", d.Args))));
        result.Applied.ShouldBeTrue();
        vm.CommandManager.UndoCount.ShouldBe(undoCount + 1, $"'{kind}' must be exactly one undo step");
        AssertEdited(kind, vm, before);

        vm.CommandManager.Undo();
        vm.ShouldMatch(before, $"one undo restores the design after '{kind}'");
    }

    [AvaloniaFact]
    public async Task SyntaxError_LeavesTheDesignUntouched()
    {
        var vm = await LoadExampleAsync();
        var before = ApplierOf(vm).Generate();
        var undoCount = vm.CommandManager.UndoCount;

        var result = ApplierOf(vm).Apply(before.Replace("placements:", "placements: [") );

        result.Applied.ShouldBeFalse();
        result.HasErrors.ShouldBeTrue();
        result.Diagnostics.ShouldAllBe(d => d.Line > 0);
        vm.CommandManager.UndoCount.ShouldBe(undoCount);
        ApplierOf(vm).Generate().ShouldBe(before);
    }

    [AvaloniaFact]
    public async Task OneBadEntry_BlocksTheWholeApply()
    {
        var vm = await LoadExampleAsync();
        var document = Document(vm);
        var edited = document with
        {
            Instances = document.Instances
                .Select(i => i.Name == Splitter ? i with { X = i.X + 50 } : i)
                .Append(new DesignTextInstance("ghost", "No Such Part", "Demo PDK", 100, 1200, 0, new Dictionary<int, double>()))
                .ToList(),
        };
        var text = DesignTextWriter.Write(edited);

        var result = ApplierOf(vm).Apply(text);

        result.Applied.ShouldBeFalse();
        var error = result.Diagnostics.ShouldHaveSingleItem();
        error.MessageKey.ShouldBe(DesignTextMessages.UnknownTemplate);
        text.Split('\n')[error.Line - 1].ShouldContain("ghost:", customMessage: "the error points at the instance's line");
        vm.ShouldMatch(document, "the valid move is not applied either");
    }

    [AvaloniaTheory]
    [InlineData(1e9, DesignTextMessages.SliderRange)]
    [InlineData(45.0, DesignTextMessages.BadRotation)]
    public async Task OutOfRangeValues_AreErrors(double value, string key)
    {
        var vm = await LoadExampleAsync();
        var text = With(Document(vm), Splitter, i => key == DesignTextMessages.SliderRange
            ? i with { Settings = new Dictionary<int, double>(i.Settings) { [0] = value } }
            : i with { Rotation = value });

        ApplierOf(vm).Check(text).Diagnostics.ShouldContain(d => d.MessageKey == key);
    }

    [AvaloniaFact]
    public async Task LockedComponent_CannotBeMovedFromText()
    {
        var vm = await LoadExampleAsync();
        vm.Canvas.Components.Single(c => c.Component.Identifier == Splitter).Component.IsLocked = true;

        var result = ApplierOf(vm).Apply(With(Document(vm), Splitter, i => i with { X = i.X + 10 }));

        result.Diagnostics.ShouldContain(d => d.MessageKey == DesignTextMessages.Locked);
    }

    private static string Edit(string kind, DesignTextDocument doc) => kind switch
    {
        "move" => With(doc, Splitter, i => i with { X = 300.25, Y = 480 }),
        "rotate" => With(doc, Coupler, i => i with { Rotation = 90 }),
        "parameter" => With(doc, Splitter, i => i with { Settings = new Dictionary<int, double>(i.Settings) { [0] = 0.5 } }),
        "add component" => DesignTextWriter.Write(doc with
        {
            Instances = doc.Instances.Append(new DesignTextInstance("extra_coupler", "Grating Coupler", "Demo PDK", 100, 1500, 0,
                new Dictionary<int, double>())).ToList(),
        }),
        "remove component" => DesignTextWriter.Write(doc with
        {
            Instances = doc.Instances.Where(i => i.Name != "mzi_detector_cross").ToList(),
            Connections = doc.Connections.Where(c => c.Key.First.Instance != "mzi_detector_cross" && c.Key.Second.Instance != "mzi_detector_cross").ToList(),
        }),
        "add connection" => DesignTextWriter.Write(doc with { Connections = doc.Connections.Append(FirstRoute).ToList() }),
        "remove connection" => DesignTextWriter.Write(WithoutFirstRoute(doc)),
        "bend radius" => DesignTextWriter.Write(doc with { Connections = doc.Connections.Select((c, n) => n == 0 ? c with { BendRadius = 25 } : c).ToList() }),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static void AssertEdited(string kind, CAP.Avalonia.ViewModels.MainViewModel vm, DesignTextDocument before)
    {
        var after = Document(vm);
        var splitter = after.Instances.Single(i => i.Name == Splitter);
        switch (kind)
        {
            case "move": (splitter.X, splitter.Y).ShouldBe((300.25, 480)); break;
            case "rotate": after.Instances.Single(i => i.Name == Coupler).Rotation.ShouldBe(90); break;
            case "parameter": splitter.Settings[0].ShouldBe(0.5, 1e-9); break;
            case "add component": after.Instances.Count.ShouldBe(before.Instances.Count + 1); break;
            case "remove component": after.Instances.ShouldNotContain(i => i.Name == "mzi_detector_cross"); break;
            case "add connection": after.Connections.ShouldContain(c => c.Key == FirstRoute.Key); break;
            case "remove connection": after.Connections.ShouldNotContain(c => c.Key == FirstRoute.Key); break;
            case "bend radius": after.Connections.Single(c => c.Key == before.Connections[0].Key).BendRadius.ShouldBe(25); break;
        }
    }

    private static readonly DesignTextConnection FirstRoute = new(new DesignTextPort(Coupler, "waveguide"),
        new DesignTextPort(Splitter, "in"), 10, false, Array.Empty<(double, double)>());

    private static DesignTextDocument WithoutFirstRoute(DesignTextDocument doc) =>
        doc with { Connections = doc.Connections.Where(c => c.Key != FirstRoute.Key).ToList() };
}
