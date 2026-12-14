using System.Text.Json;
using CAP_Core.Components.Core;
using CAP_Core.Routing;
using CAP_DataAccess.Persistence;
using CAP_DataAccess.Persistence.DTOs;
using Shouldly;

namespace UnitTests.Routing;

/// <summary>Group routing keeps its physical cell reference through persistence and copying.</summary>
public sealed class GroupRoutingGridPersistenceTests
{
    [Fact]
    public void NativeJsonRoundTrip_PreservesGridOrigin()
    {
        var group = new ComponentGroup("Cell") { RoutingGridOrigin = new RoutingGridOrigin(1.25, -457) };
        var json = JsonSerializer.Serialize(ComponentGroupSerializer.ToDto(group));

        var restored = ComponentGroupSerializer.FromDto(
            JsonSerializer.Deserialize<ComponentGroupDto>(json)!, new Dictionary<string, Component>());

        restored.RoutingGridOrigin.ShouldBe(group.RoutingGridOrigin);
    }

    [Fact]
    public void LegacyJsonWithoutOrigin_LeavesGridInitializationToTheEditScope()
    {
        var dto = JsonSerializer.Deserialize<ComponentGroupDto>("{\"GroupName\":\"Cell\"}")!;

        var restored = ComponentGroupSerializer.FromDto(dto, new Dictionary<string, Component>());

        restored.RoutingGridOrigin.ShouldBeNull();
    }

    [Fact]
    public void DeepCopy_PreservesGridOrigin()
    {
        var group = new ComponentGroup("Cell") { RoutingGridOrigin = new RoutingGridOrigin(1.25, -457) };

        group.DeepCopy().RoutingGridOrigin.ShouldBe(group.RoutingGridOrigin);
    }
}
