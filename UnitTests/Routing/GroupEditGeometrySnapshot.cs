using System.Text.Json;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_Core.Routing.CrossingInsertion;
using Shouldly;

namespace UnitTests.Routing;

/// <summary>
/// Serialized wires, crossings and freeze states of the canvas, compared after a move (only the
/// wires of the moved component may change) and after undo (everything must match exactly).
/// </summary>
internal sealed record GroupEditGeometrySnapshot(Dictionary<Guid, string> Wires, Dictionary<string, string> Crossings,
    Dictionary<Guid, bool> Frozen)
{
    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };

    internal static GroupEditGeometrySnapshot Capture(DesignCanvasViewModel canvas)
    {
        var connections = canvas.ConnectionManager.Connections;
        var wires = connections.ToDictionary(c => c.Id, c => JsonSerializer.Serialize(new
        {
            Start = Pin(c.StartPin), End = Pin(c.EndPin), c.IsBlockedFallback, c.FailureReason,
            c.RoutedPath?.IsInvalidGeometry, c.RoutedPath?.IsPlaceholderGeometry,
            Segments = c.RoutedPath?.Segments.Select(s => new
            {
                Type = s.GetType().Name, Geometry = JsonSerializer.Serialize(s, s.GetType(), Options)
            }).ToArray()
        }, Options));
        var crossings = canvas.Components.Select(v => v.Component).Where(CrossingComponentCatalog.IsCrossing)
            .ToDictionary(c => c.Identifier, c => JsonSerializer.Serialize(new
            {
                c.Id, c.PhysicalX, c.PhysicalY, c.RotationDegrees,
                Pins = c.PhysicalPins.Select(p => new
                {
                    Pin = Pin(p), Position = p.GetAbsolutePosition(),
                    Wires = connections.Where(w => w.StartPin == p || w.EndPin == p).Select(w => w.Id).Order().ToArray()
                }).ToArray()
            }, Options));
        return new(wires, crossings, connections.ToDictionary(c => c.Id, c => c.IsRouteFrozen));
    }

    internal void AssertPreserved(DesignCanvasViewModel canvas, ISet<Guid>? affected = null)
    {
        var actual = Capture(canvas);
        actual.Wires.Keys.Order().ShouldBe(Wires.Keys.Order(), "connection identities");
        foreach (var (id, value) in Wires)
        {
            using var expectedWire = JsonDocument.Parse(value);
            using var actualWire = JsonDocument.Parse(actual.Wires[id]);
            foreach (var endpoint in new[] { "Start", "End" })
                actualWire.RootElement.GetProperty(endpoint).GetString()
                    .ShouldBe(expectedWire.RootElement.GetProperty(endpoint).GetString(), $"{id}/{endpoint}");
            if (affected == null) actual.Frozen[id].ShouldBe(Frozen[id], $"restored freeze state of {id}");
        }
        foreach (var (id, value) in Wires.Where(w => affected == null || !affected.Contains(w.Key)))
        {
            if (affected == null) actual.Wires[id].ShouldBe(value, $"exact undo of wire {id}");
            else AssertJson(value, actual.Wires[id], $"wire {id}");
        }
        actual.Crossings.Keys.Order().ShouldBe(Crossings.Keys.Order(), "crossing identities");
        foreach (var (id, value) in Crossings)
            actual.Crossings[id].ShouldBe(value, $"crossing pose and pin-to-wire topology of {id}");
    }

    private static string Pin(PhysicalPin pin) => $"{pin.ParentComponent.Id}/{pin.PinId}/{pin.Name}";

    private static void AssertJson(string expected, string actual, string context)
    {
        using var left = JsonDocument.Parse(expected);
        using var right = JsonDocument.Parse(actual);
        Compare(left.RootElement, right.RootElement, context);
    }

    private static void Compare(JsonElement expected, JsonElement actual, string context)
    {
        actual.ValueKind.ShouldBe(expected.ValueKind, context);
        if (expected.ValueKind == JsonValueKind.Number)
            actual.GetDouble().ShouldBe(expected.GetDouble(), 1e-9, context);
        else if (expected.ValueKind == JsonValueKind.Object)
        {
            actual.EnumerateObject().Select(p => p.Name).ShouldBe(expected.EnumerateObject().Select(p => p.Name), context);
            foreach (var property in expected.EnumerateObject())
                Compare(property.Value, actual.GetProperty(property.Name), context + "/" + property.Name);
        }
        else if (expected.ValueKind == JsonValueKind.Array)
        {
            actual.GetArrayLength().ShouldBe(expected.GetArrayLength(), context);
            for (int i = 0; i < expected.GetArrayLength(); i++)
                Compare(expected[i], actual[i], context + $"/{i}");
        }
        else if (expected.ValueKind == JsonValueKind.String && expected.GetString()!.StartsWith('{'))
            AssertJson(expected.GetString()!, actual.GetString()!, context);
        else
            actual.ToString().ShouldBe(expected.ToString(), context);
    }
}
