using System.Diagnostics;
using CAP_Core.Solvers.Fdtd.FieldView.Volume;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView.Volume;

/// <summary>Camera, projection, software rendering and wireframe of the 3D field view.</summary>
public class FdtdVolumeRendererTests
{
    private const int Width = 360, Height = 240;
    private static readonly FdtdFieldVolume Volume = SyntheticFieldVolumeFactory.Bend();

    [Fact]
    public void Projector_PutsTheVolumeCentreInTheViewCentre()
    {
        var projector = new FdtdVolumeProjector(Volume, FdtdVolumeCamera.Default, Width, Height);

        var (x, y, _) = projector.Project(1, 1, 0);

        x.ShouldBe(Width / 2.0, 1e-9);
        y.ShouldBe(Height / 2.0, 1e-9);
    }

    [Fact]
    public void TopView_KeepsChipCoordinatesUpright()
    {
        var top = new FdtdVolumeCamera(0, 89.9, 1, 0, 0);
        var projector = new FdtdVolumeProjector(Volume, top, Width, Height);

        var (xRight, _, _) = projector.Project(3, 1, 0);
        var (_, yUp, _) = projector.Project(1, 3, 0);

        xRight.ShouldBeGreaterThan(Width / 2.0);
        yUp.ShouldBeLessThan(Height / 2.0, "larger y must be higher on screen");
    }

    [Fact]
    public void Zoom_ScalesTheProjection()
    {
        var near = new FdtdVolumeProjector(Volume, FdtdVolumeCamera.Default.Zoomed(2), Width, Height);
        var far = new FdtdVolumeProjector(Volume, FdtdVolumeCamera.Default, Width, Height);

        near.Scale.ShouldBe(2 * far.Scale, 1e-9);
    }

    [Fact]
    public void Camera_ClampsPitchAndZoom()
    {
        var camera = FdtdVolumeCamera.Default.Orbit(0, 500).Zoomed(1000);

        camera.PitchDegrees.ShouldBe(89);
        camera.Zoom.ShouldBe(FdtdVolumeCamera.MaxZoom);
        FdtdVolumeCamera.Default.Zoomed(1e-6).Zoom.ShouldBe(FdtdVolumeCamera.MinZoom);
    }

    [Fact]
    public void VolumeMode_ShowsTheGuidedLightAgainstABackground()
    {
        var r = Render(FdtdVolumeRenderMode.Volume);

        var lit = r.Values.Where(v => !float.IsNaN(v)).ToList();
        lit.ShouldNotBeEmpty();
        lit.Max().ShouldBeGreaterThan(0.9f);
        r.Values.Count(float.IsNaN).ShouldBeGreaterThan(r.Values.Length / 2, "most rays miss the thin guide");
    }

    [Fact]
    public void IsoSurface_IsOneShadedToneThatShrinksWithAHigherLevel()
    {
        var r = Render(FdtdVolumeRenderMode.IsoSurface, iso: 0.5f);

        var lit = Enumerable.Range(0, r.Values.Length).Where(p => !float.IsNaN(r.Values[p])).ToList();
        lit.ShouldNotBeEmpty();
        lit.ShouldAllBe(p => r.Values[p] == FdtdVolumeRenderer.IsoSurfaceTone);
        Render(FdtdVolumeRenderMode.IsoSurface, iso: 0.9f).Values.Count(v => !float.IsNaN(v)).ShouldBeLessThan(lit.Count);
        lit.Select(p => r.Shade[p]).Distinct().Count().ShouldBeGreaterThan(1, "gradient shading varies over the surface");
    }

    [Fact]
    public void LogScale_RevealsMoreOfTheWeakField()
    {
        Render(FdtdVolumeRenderMode.Volume, log: true).Values.Count(v => !float.IsNaN(v))
            .ShouldBeGreaterThan(Render(FdtdVolumeRenderMode.Volume).Values.Count(v => !float.IsNaN(v)));
    }

    [Fact]
    public void Render_OfA48VoxelVolume_StaysInteractive()
    {
        var volume = SyntheticFieldVolumeFactory.Bend(48, 48, 24);
        FdtdVolumeRenderer.Render(volume, FdtdFieldVolume.ElectricIntensity, FdtdVolumeRenderMode.Volume, 0.3f, false,
            FdtdVolumeCamera.Default, Width, Height);

        var watch = Stopwatch.StartNew();
        FdtdVolumeRenderer.Render(volume, FdtdFieldVolume.ElectricIntensity, FdtdVolumeRenderMode.Volume, 0.3f, false,
            FdtdVolumeCamera.Default, Width, Height);

        watch.ElapsedMilliseconds.ShouldBeLessThan(1000);
    }

    [Fact]
    public void Wireframe_HasTheBoxAndTheCoreTopAndBottom()
    {
        FdtdVolumeWireframe.Box(Volume).Count.ShouldBe(12);
        var outline = SyntheticFieldFactory.Bend().Outline;
        var edges = FdtdVolumeWireframe.Outline(Volume, outline);

        edges.Count.ShouldBe(2 * outline[0].Points.Count, "the arc has too many corners for vertical edges");
        edges.ShouldContain(e => e.A.Z == Volume.CoreMaxZ);
        edges.ShouldContain(e => e.A.Z == Volume.CoreMinZ);
    }

    private static FdtdVolumeRendering Render(FdtdVolumeRenderMode mode, float iso = 0.3f, bool log = false) =>
        FdtdVolumeRenderer.Render(Volume, FdtdFieldVolume.ElectricIntensity, mode, iso, log,
            FdtdVolumeCamera.Default, Width, Height);
}
