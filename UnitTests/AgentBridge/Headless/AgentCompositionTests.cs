using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP_Core.Components.Core;
using CAP_Core.Components.Creation;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AgentBridge.Headless;

/// <summary>
/// Hierarchical composition the way an agent builds a larger circuit: the shipped
/// Mach-Zehnder interferometer becomes one library cell, and the cell is placed twice.
/// </summary>
public class AgentCompositionTests
{
    private const int MziConnectionCount = 7;

    private static async Task<JsonElement> Ok(HeadlessAgentSession session, string tool, object args)
    {
        var result = await session.Catalog.InvokeAsync(tool, JsonSerializer.SerializeToElement(args));
        result.IsError.ShouldBeFalse(result.Content[0].Text);
        return JsonDocument.Parse(result.Content[0].Text!).RootElement.Clone();
    }

    private static async Task<(HeadlessAgentSession Session, string Library)> MziCell()
    {
        var library = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lunima-mzi-" + System.Guid.NewGuid().ToString("N"))).FullName;
        var session = HeadlessAgentSession.Create(TextWriter.Null, s => s.AddSingleton(new GroupLibraryManager(library)));
        var examples = new ExampleDesignsService(new FileExampleCatalog()).FindExamplesDirectory()!;
        await session.OpenDesignAsync(Path.Combine(examples, "Mach-Zehnder Interferometer.lun"));
        var ids = session.Main.Canvas.Components.Select(c => c.Component.Identifier).ToArray();
        await Ok(session, "create_group", new { component_ids = ids, name = "MZI" });
        return (session, library);
    }

    [AvaloniaFact]
    public async Task GroupingTheInterferometer_FreezesItsWires()
    {
        var (session, library) = await MziCell();
        try
        {
            await using (session)
            {
                var cell = (ComponentGroup)session.Main.Canvas.Components.Single().Component;

                cell.InternalPaths.Count.ShouldBe(MziConnectionCount, "every wire between the parts moves into the cell");
                session.Main.Canvas.Connections.ShouldBeEmpty("no wire is left dangling into the cell");
            }
        }
        finally { Directory.Delete(library, recursive: true); }
    }

    [AvaloniaFact]
    public async Task SavedCell_PlacesAsTwoIndependentInstances()
    {
        var (session, library) = await MziCell();
        try
        {
            await using (session)
            {
                await Ok(session, "save_as_prefab", new { group_id = "MZI", prefab_name = "MZI_CELL" });
                await Ok(session, "new_design", new { });
                await Ok(session, "set_chip_size", new { width_um = 28000, height_um = 4000 });
                await Ok(session, "place_component", new { type = "MZI_CELL", x = 200, y = 200, name = "MZI0" });
                await Ok(session, "place_component", new { type = "MZI_CELL", x = 14500, y = 200, name = "MZI1" });

                var cells = session.Main.Canvas.Components.Select(c => c.Component).OfType<ComponentGroup>().ToList();
                cells.Count.ShouldBe(2);
                cells[0].ShouldNotBeSameAs(cells[1]);
                cells.ShouldAllBe(c => c.InternalPaths.Count == MziConnectionCount);
            }
        }
        finally { Directory.Delete(library, recursive: true); }
    }
}
