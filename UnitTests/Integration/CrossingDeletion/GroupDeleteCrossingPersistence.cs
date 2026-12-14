using System.Text.Json;
using Shouldly;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;

namespace UnitTests.Integration;

internal static class GroupDeleteCrossingPersistence
{
    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };

    internal static string Capture(DesignCanvasViewModel canvas) => JsonSerializer.Serialize(new
    {
        Components = canvas.Components.Select(vm => vm.Component).OrderBy(component => component.Identifier).Select(component => new
        {
            Identity = Identity(component), component.Identifier, component.PhysicalX, component.PhysicalY, component.RotationDegrees,
            Pins = component.PhysicalPins.OrderBy(pin => pin.Name).Select(pin => new
            {
                pin.Name, Position = pin.GetAbsolutePosition(), pin.AngleDegrees,
                Wires = canvas.ConnectionManager.Connections.Where(wire => wire.StartPin == pin || wire.EndPin == pin)
                    .Select(wire => wire.Id).Order().ToArray()
            }).ToArray()
        }).ToArray(),
        Wires = canvas.ConnectionManager.Connections.OrderBy(wire => wire.Id).Select(wire => new
        {
            wire.Id, Start = Pin(wire.StartPin), End = Pin(wire.EndPin),
            wire.IsBlockedFallback, wire.FailureReason,
            wire.RoutedPath?.IsInvalidGeometry, wire.RoutedPath?.IsPlaceholderGeometry,
            Segments = wire.RoutedPath?.Segments.Select(segment => new
            {
                Type = segment.GetType().Name,
                Geometry = JsonSerializer.SerializeToElement(segment, segment.GetType(), Options)
            }).ToArray()
        }).ToArray()
    }, Options);

    internal static void AssertPreserved(string expected, DesignCanvasViewModel canvas, bool verifyGeometry)
    {
        using var left = JsonDocument.Parse(expected);
        using var right = JsonDocument.Parse(Capture(canvas));
        Compare(left.RootElement, right.RootElement, "saved design", verifyGeometry);
    }

    private static void Compare(JsonElement expected, JsonElement actual, string path, bool verifyGeometry)
    {
        if (!verifyGeometry && path.EndsWith("/Geometry", StringComparison.Ordinal)) return;
        actual.ValueKind.ShouldBe(expected.ValueKind, path);
        // Reload reconstructs curves; use the existing group-geometry tolerance for floating-point roundoff.
        if (expected.ValueKind == JsonValueKind.Number)
            actual.GetDouble().ShouldBe(expected.GetDouble(), 1e-9, path);
        else if (expected.ValueKind == JsonValueKind.Object)
        {
            actual.EnumerateObject().Select(property => property.Name)
                .ShouldBe(expected.EnumerateObject().Select(property => property.Name), path);
            foreach (var property in expected.EnumerateObject())
                Compare(property.Value, actual.GetProperty(property.Name), path + "/" + property.Name, verifyGeometry);
        }
        else if (expected.ValueKind == JsonValueKind.Array)
        {
            actual.GetArrayLength().ShouldBe(expected.GetArrayLength(), path);
            for (var i = 0; i < expected.GetArrayLength(); i++) Compare(expected[i], actual[i], path + $"/{i}", verifyGeometry);
        }
        else actual.ToString().ShouldBe(expected.ToString(), path);
    }

    // Groups reload by identifier; leaf component IDs persist, while physical pin GUIDs are runtime identities.
    private static string Pin(PhysicalPin pin) => $"{Identity(pin.ParentComponent)}/{pin.Name}";
    private static string Identity(Component component) => component is ComponentGroup
        ? component.Identifier : component.Id.ToString();
}
