using CAP_Core.DesignText;
using Shouldly;
using Xunit;

namespace UnitTests.DesignText;

/// <summary>Change detection between the design's text and the edited text.</summary>
public class DesignTextDiffTests
{
    private static DesignTextInstance Instance(string name, double x = 0, double y = 0, double rotation = 0,
        Dictionary<int, double>? settings = null, string component = "MMI") =>
        new(name, component, "Demo PDK", x, y, rotation, settings ?? new Dictionary<int, double>());

    private static DesignTextConnection Route(string from, string to, double? radius = 10) =>
        new(new DesignTextPort(from, "o1"), new DesignTextPort(to, "o2"), radius, false, Array.Empty<(double, double)>());

    private static DesignTextDocument Doc(IEnumerable<DesignTextInstance> instances, params DesignTextConnection[] routes) =>
        new(instances.ToList(), routes);

    [Fact]
    public void Compute_SameDesign_HasNoEdits()
    {
        var doc = Doc(new[] { Instance("a"), Instance("b", 100) }, Route("a", "b"));

        DesignTextDiff.Compute(doc, doc).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void Compute_ValuesBelowTheWrittenPrecision_AreNotEdits()
    {
        var current = Doc(new[] { Instance("a", x: 260.0000001, rotation: 359.9999999) });
        var desired = Doc(new[] { Instance("a", x: 260, rotation: 0) });

        DesignTextDiff.Compute(current, desired).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void Compute_DetectsEveryEditKind()
    {
        var current = Doc(new[] { Instance("a"), Instance("b", 100, settings: new() { [0] = 0.5 }), Instance("gone") },
            Route("a", "b"), Route("b", "gone"));
        var desired = Doc(new[] { Instance("a", x: 5, rotation: 90), Instance("b", 100, settings: new() { [0] = 0.7 }), Instance("new", 300) },
            Route("a", "b", radius: 40), Route("b", "new"));

        var changes = DesignTextDiff.Compute(current, desired);

        changes.Errors.ShouldBeEmpty();
        changes.RemovedInstances.ShouldHaveSingleItem().Name.ShouldBe("gone");
        changes.AddedInstances.ShouldHaveSingleItem().Name.ShouldBe("new");
        var moved = changes.ChangedInstances.Single(c => c.Desired.Name == "a");
        moved.Moved.ShouldBeTrue();
        moved.Rotated.ShouldBeTrue();
        changes.ChangedInstances.Single(c => c.Desired.Name == "b").Settings[0].ShouldBe(0.7);
        changes.ChangedBendRadii.ShouldHaveSingleItem().BendRadius.ShouldBe(40);
        changes.RemovedConnections.ShouldHaveSingleItem().To.Instance.ShouldBe("gone");
        changes.AddedConnections.ShouldHaveSingleItem().To.Instance.ShouldBe("new");
        changes.Count.ShouldBe(8);
    }

    [Fact]
    public void Compute_ConnectionDirection_DoesNotMatter()
    {
        var forward = new DesignTextConnection(new("a", "o1"), new("b", "o2"), 10, false, Array.Empty<(double, double)>());
        var reversed = new DesignTextConnection(new("b", "o2"), new("a", "o1"), 10, false, Array.Empty<(double, double)>());

        DesignTextDiff.Compute(Doc(new[] { Instance("a"), Instance("b") }, forward),
            Doc(new[] { Instance("a"), Instance("b") }, reversed)).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void Compute_ChangedComponentType_IsAnError()
    {
        var changes = DesignTextDiff.Compute(Doc(new[] { Instance("a") }), Doc(new[] { Instance("a", component: "Ring") }));

        changes.Errors.ShouldHaveSingleItem().MessageKey.ShouldBe(DesignTextMessages.ComponentChanged);
    }

    [Fact]
    public void Compute_EditedFrozenWaypoints_IsAnError()
    {
        var frozen = new DesignTextConnection(new("a", "o1"), new("b", "o2"), 10, true, new List<(double, double)> { (0, 0), (5, 0) });
        var moved = frozen with { Waypoints = new List<(double, double)> { (0, 0), (6, 0) } };
        var instances = new[] { Instance("a"), Instance("b") };

        DesignTextDiff.Compute(Doc(instances, frozen), Doc(instances, moved))
            .Errors.ShouldHaveSingleItem().MessageKey.ShouldBe(DesignTextMessages.FrozenEdited);
    }

    [Theory]
    [InlineData(-90, 270)]
    [InlineData(450, 90)]
    [InlineData(360, 0)]
    public void Normalize_MapsIntoOneTurn(double input, double expected) =>
        DesignTextDiff.Normalize(input).ShouldBe(expected, 1e-9);
}
