using System.Collections.ObjectModel;
using System.Globalization;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_Core.Solvers.Fdtd.FieldView.Volume;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FieldView.Volume;

/// <summary>
/// 3D part of the field view: a scrollable axis slice of the recorded volume (fixed colour
/// scale, linear or dB, any component) and a rotatable 3D view, both over the waveguide.
/// Slices are cut and coloured on a worker thread; a newer request supersedes an older one,
/// so dragging the slider never blocks the UI thread.
/// </summary>
public partial class FdtdVolumeViewModel : ObservableObject
{
    private IReadOnlyList<FdtdPolygon> _outline = Array.Empty<FdtdPolygon>();
    private int _sliceGeneration;
    private bool _suppressRefresh;

    /// <summary>The volume shown, or null for 2D fields and fields without a volume.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVolume))]
    private FdtdFieldVolume? _volume;

    /// <summary>Index into <see cref="ComponentLabels"/> of the component shown.</summary>
    [ObservableProperty]
    private int _selectedComponentIndex;

    /// <summary>Slice axis: 0 = x, 1 = y, 2 = z (chip plane).</summary>
    [ObservableProperty]
    private int _axisIndex = (int)FdtdVolumeAxis.Z;

    /// <summary>Slice position along the axis, in voxels.</summary>
    [ObservableProperty]
    private int _sliceIndex;

    /// <summary>Largest <see cref="SliceIndex"/> on the current axis.</summary>
    [ObservableProperty]
    private int _sliceMaximum;

    /// <summary>True for the dB scale (<see cref="FdtdVolumeSlicer.LogFloorDb"/>…0 dB), false for linear.</summary>
    [ObservableProperty]
    private bool _isLogScale;

    /// <summary>Extent and waveguide cross-section of the slice, for the field canvas.</summary>
    [ObservableProperty]
    private FdtdFieldData? _sliceFrame;

    /// <summary>Colourised slice.</summary>
    [ObservableProperty]
    private FdtdFieldImage? _sliceImage;

    /// <summary>Slice caption, e.g. "z = 0.00 µm · |E|² · core plane".</summary>
    [ObservableProperty]
    private string _sliceText = string.Empty;

    /// <summary>True when the shown component is signed (diverging colour scale).</summary>
    [ObservableProperty]
    private bool _isSignedComponent;

    /// <summary>Ends of the fixed colour scale, e.g. ("0", "max") or ("-40 dB", "0 dB").</summary>
    [ObservableProperty]
    private string _scaleMinText = "0";

    /// <summary>Upper end of the fixed colour scale.</summary>
    [ObservableProperty]
    private string _scaleMaxText = "max";

    /// <summary>Result of the last export, empty before the first.</summary>
    [ObservableProperty]
    private string _exportStatus = string.Empty;

    /// <summary>The slice currently shown (null until the first slice is cut).</summary>
    public FdtdVolumeSlice? CurrentSlice { get; private set; }

    /// <summary>Components of the volume in display order.</summary>
    public ObservableCollection<string> ComponentLabels { get; } = new();

    /// <summary>Axis names in <see cref="AxisIndex"/> order.</summary>
    public IReadOnlyList<string> AxisLabels { get; } = new[] { "x", "y", "z" };

    /// <summary>True when a volume is loaded.</summary>
    public bool HasVolume => Volume != null;

    /// <summary>Save dialog for the exports; exports are disabled without one.</summary>
    public IFileDialogService? FileDialogService { get; set; }

    /// <summary>Component currently shown.</summary>
    public string SelectedComponent =>
        Volume == null ? FdtdFieldVolume.ElectricIntensity
            : ComponentLabels.ElementAtOrDefault(SelectedComponentIndex) ?? Volume.AvailableComponents[0];

    /// <summary>The selected axis.</summary>
    public FdtdVolumeAxis Axis => (FdtdVolumeAxis)Math.Clamp(AxisIndex, 0, 2);

    /// <summary>
    /// Shows <paramref name="volume"/> with the waveguide <paramref name="outline"/>: z slice
    /// through the core, |E|², linear scale, default camera. Null clears the view.
    /// </summary>
    public async Task ShowAsync(FdtdFieldVolume? volume, IReadOnlyList<FdtdPolygon> outline)
    {
        _outline = outline ?? Array.Empty<FdtdPolygon>();
        ++_sliceGeneration;
        ComponentLabels.Clear();
        Volume = volume;
        ExportStatus = string.Empty;
        if (volume == null)
        {
            SliceFrame = null;
            SliceImage = null;
            CurrentSlice = null;
            SliceText = string.Empty;
            ViewImage = null;
            return;
        }
        _suppressRefresh = true;
        // A list bound while empty dropped its selection; a real change lets it select again.
        SelectedComponentIndex = -1;
        foreach (var component in volume.AvailableComponents)
            ComponentLabels.Add(component);
        _camera = FdtdVolumeCamera.Default;
        SelectedComponentIndex = 0;
        IsLogScale = false;
        AxisIndex = (int)FdtdVolumeAxis.Z;
        _suppressRefresh = false;
        ResetSliceRange(CoreMidIndex(volume));
        await Task.WhenAll(RefreshSliceAsync(), RenderViewAsync());
    }

    /// <summary>Cuts and colours the current slice off the UI thread; the newest request wins.</summary>
    public async Task RefreshSliceAsync()
    {
        if (Volume is not { } volume)
            return;
        var generation = ++_sliceGeneration;
        var (component, axis, index, log, outline) = (SelectedComponent, Axis, SliceIndex, IsLogScale, _outline);
        var (slice, image) = await Task.Run(() =>
        {
            var s = FdtdVolumeSlicer.Slice(volume, component, axis, index, log, outline);
            return (s, FdtdVolumeImages.Colourise(s, signed: !FdtdFieldVolume.IsIntensity(component)));
        }).ConfigureAwait(true);
        if (generation != _sliceGeneration || !ReferenceEquals(volume, Volume))
            return;
        CurrentSlice = slice;
        SliceFrame = new FdtdFieldData
        {
            Width = slice.Width, Height = slice.Height,
            MinX = slice.MinU, MaxX = slice.MaxU, MinY = slice.MinV, MaxY = slice.MaxV,
            Outline = slice.Outline,
        };
        SliceImage = image;
        SliceText = DescribeSlice(volume, axis, slice.Position, component);
        IsSignedComponent = !FdtdFieldVolume.IsIntensity(component);
        (ScaleMinText, ScaleMaxText) = ScaleEnds(IsSignedComponent, log);
    }

    partial void OnSelectedComponentIndexChanged(int value)
    {
        if (_suppressRefresh)
            return;
        _ = RefreshSliceAsync();
        _ = RenderViewAsync();
    }

    partial void OnAxisIndexChanged(int value)
    {
        if (_suppressRefresh)
            return;
        if (Volume is { } volume)
            ResetSliceRange(volume.Extent(Axis).Count / 2);
        _ = RefreshSliceAsync();
    }

    partial void OnSliceIndexChanged(int value)
    {
        if (!_suppressRefresh)
            _ = RefreshSliceAsync();
    }

    partial void OnIsLogScaleChanged(bool value)
    {
        if (_suppressRefresh)
            return;
        _ = RefreshSliceAsync();
        _ = RenderViewAsync();
    }

    private void ResetSliceRange(int index)
    {
        SliceMaximum = Volume == null ? 0 : Volume.Extent(Axis).Count - 1;
        var wasSuppressed = _suppressRefresh;
        _suppressRefresh = true;
        SliceIndex = Math.Clamp(index, 0, SliceMaximum);
        _suppressRefresh = wasSuppressed;
    }

    /// <summary>The z voxel closest to the middle of the core, where the guided light is strongest.</summary>
    internal static int CoreMidIndex(FdtdFieldVolume volume)
    {
        var mid = (volume.CoreMinZ + volume.CoreMaxZ) / 2;
        var cell = (volume.MaxZ - volume.MinZ) / volume.Nz;
        return Math.Clamp((int)Math.Floor((mid - volume.MinZ) / cell), 0, volume.Nz - 1);
    }

    /// <summary>Labels of the colour scale ends: dB below the volume maximum, or the normalised range.</summary>
    internal static (string Min, string Max) ScaleEnds(bool signed, bool logScale)
    {
        if (logScale)
        {
            var floor = string.Format(CultureInfo.CurrentCulture, "{0:0} dB", FdtdVolumeSlicer.LogFloorDb);
            return signed ? ("-0 dB", "+0 dB") : (floor, "0 dB");
        }
        return signed ? ("-max", "+max") : ("0", "max");
    }

    private static string DescribeSlice(FdtdFieldVolume volume, FdtdVolumeAxis axis, double position, string component)
    {
        var text = string.Format(CultureInfo.CurrentCulture, Translate("FieldView.Volume.Slice"),
            axis.ToString().ToLowerInvariant(), position, component, volume.WavelengthUm * 1000);
        var inCore = axis == FdtdVolumeAxis.Z && position >= volume.CoreMinZ && position <= volume.CoreMaxZ;
        return inCore ? text + Translate("FieldView.Volume.InCore") : text;
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}
