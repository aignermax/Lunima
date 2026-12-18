using CAP_Core.Export.LayoutPlan;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Export.NativeGds;
using CAP_Core.Export.NativeGds.Gdsii;
using CAP_Core.Routing;
using CAP_Core.Routing.WaveguideCompanions;
using Shouldly;
using Xunit;

namespace UnitTests.Export.NativeGds;

/// <summary>
/// The captured design is a copy: editing the live design after the capture — moving parts,
/// re-routing, changing pins, widths or the process — must not change what the worker builds.
/// </summary>
public class NativeGdsDesignCaptureTests
{
    private sealed class Fixture
    {
        public Fixture()
        {
            A = Part(0, 0);
            B = Part(400, 100);
            Connection = new WaveguideConnection { StartPin = A.PhysicalPins[1], EndPin = B.PhysicalPins[0] };
            var path = new RoutedPath();
            path.Segments.Add(new StraightSegment(250, 45, 300, 45, 0));
            path.Segments.Add(new BendSegment(300, -5, 50, 0, 90));
            Connection.RestoreCachedPath(path);
            var band = new WaveguideCompanionSpec(new[]
            {
                new WaveguideCompanionLayer("TRENCH", 2, 0, WaveguideCompanionRole.Trench, 8.0, null),
            });
            Input = new NativeGdsDesignInput
            {
                Components = new[] { A, B }, Connections = new[] { Connection },
                CompanionProvider = (_, _) => CompanionEnabled ? band : WaveguideCompanionSpec.Empty,
                DieOutlines = new[] { new NativeGdsRectangle(0, 0, 1000, 500) },
            };
        }

        public Component A { get; }
        public Component B { get; }
        public WaveguideConnection Connection { get; }
        public NativeGdsDesignInput Input { get; }
        public bool CompanionEnabled { get; set; } = true;

        private static Component Part(double x, double y)
        {
            var comp = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
            comp.PhysicalX = x;
            comp.PhysicalY = y;
            comp.WidthMicrometers = 250;
            comp.HeightMicrometers = 60;
            comp.PhysicalPins[1].OffsetYMicrometers = 45;
            comp.NazcaFunctionName = "demo_pdk.wg";
            comp.NazcaOriginOffsetY = 30;
            return comp;
        }

        public void MutateEverything()
        {
            A.PhysicalX += 77;
            B.RotationDegrees = 90;
            B.PhysicalPins[0].OffsetYMicrometers = 3;
            B.PhysicalPins[0].Name = "renamed";
            foreach (var segment in Connection.GetPathSegments())
            {
                segment.StartPoint = (segment.StartPoint.X + 5, segment.StartPoint.Y + 5);
                segment.EndPoint = (segment.EndPoint.X + 5, segment.EndPoint.Y + 5);
                if (segment is BendSegment bend)
                    bend.RadiusMicrometers = 10;
            }
            Connection.WidthMicrometers = 3;
            CompanionEnabled = false;
        }
    }

    private static byte[] Build(NativeGdsCapturedDesign design) =>
        GdsLibraryWriter.ToBytes(NativeGdsLayoutBuilder.Build(design, null, new NativeGdsExportReport()));

    [Fact]
    public void EditingTheLiveDesignAfterCapture_DoesNotChangeTheOutput()
    {
        var reference = Build(NativeGdsDesignCapture.Capture(new Fixture().Input));
        var fixture = new Fixture();
        var captured = NativeGdsDesignCapture.Capture(fixture.Input);

        fixture.MutateEverything();

        Build(captured).ShouldBe(reference);
        Build(NativeGdsDesignCapture.Capture(fixture.Input)).ShouldNotBe(reference, "the edits do change a fresh capture");
    }

    [Fact]
    public void CapturedRoutes_HoldPrivateSegmentCopies()
    {
        var fixture = new Fixture();
        var captured = NativeGdsDesignCapture.Capture(fixture.Input);

        var live = fixture.Connection.GetPathSegments();
        var route = captured.Layout.Connections.Single();
        var copies = route.Segments;

        copies.Count.ShouldBe(live.Count);
        copies.ShouldAllBe(copy => !live.Contains(copy));
        route.DrawsCompanions.ShouldBeTrue();
        route.CompanionBands.Select(b => b.Layer).ShouldBe(new[] { new LayoutLayer(2, 0) });
    }
}
