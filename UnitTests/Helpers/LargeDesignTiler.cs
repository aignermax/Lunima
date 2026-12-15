using System.Text.Json.Nodes;

namespace UnitTests.Helpers;

/// <summary>
/// Builds a large design for load-path tests by tiling a small .lun design: each copy gets its
/// own identifiers and sits below the previous one, and its connections are re-indexed.
/// </summary>
public static class LargeDesignTiler
{
    /// <summary>
    /// Writes a temp copy of <paramref name="sourcePath"/> tiled until it holds at least
    /// <paramref name="minimumConnections"/> top-level connections; returns the temp path.
    /// </summary>
    public static string WriteTiledCopy(string sourcePath, int minimumConnections)
    {
        var source = JsonNode.Parse(File.ReadAllText(sourcePath))!.AsObject();
        var components = source["Components"]!.AsArray();
        var connections = source["Connections"]!.AsArray();
        double height = source["ChipHeightMicrometers"]!.GetValue<double>();
        int copies = (minimumConnections + connections.Count - 1) / connections.Count;
        var tiledComponents = new JsonArray();
        var tiledConnections = new JsonArray();
        for (int copy = 0; copy < copies; copy++)
        {
            foreach (var component in components)
                tiledComponents.Add(Shift(component!.DeepClone().AsObject(), copy, height));
            foreach (var connection in connections)
                tiledConnections.Add(Reindex(connection!.DeepClone().AsObject(), copy, components.Count));
        }
        source["Components"] = tiledComponents;
        source["Connections"] = tiledConnections;
        source["ChipHeightMicrometers"] = height * copies;
        var path = Path.Combine(Path.GetTempPath(), $"lunima-tiled-{Guid.NewGuid():N}.lun");
        File.WriteAllText(path, source.ToJsonString());
        return path;
    }

    private static JsonObject Shift(JsonObject component, int copy, double height)
    {
        component["Identifier"] = $"{component["Identifier"]!.GetValue<string>()}_t{copy}";
        component["Y"] = component["Y"]!.GetValue<double>() + copy * height;
        return component;
    }

    private static JsonObject Reindex(JsonObject connection, int copy, int componentsPerCopy)
    {
        foreach (var end in new[] { "Start", "End" })
        {
            connection[$"{end}ComponentIndex"] = connection[$"{end}ComponentIndex"]!.GetValue<int>() + copy * componentsPerCopy;
            connection[$"{end}ComponentId"] = $"{connection[$"{end}ComponentId"]!.GetValue<string>()}_t{copy}";
        }
        return connection;
    }
}
