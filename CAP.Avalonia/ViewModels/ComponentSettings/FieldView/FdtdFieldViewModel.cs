using System.Collections.ObjectModel;
using System.Globalization;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView.Volume;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.Setup;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FieldView;

/// <summary>
/// Field view inside the component FDTD dialog: the steady-state |E|² heat map at a
/// picked wavelength and a play/pause animation of the recorded time snapshots, both
/// over the component outline, plus the physics check against |S21|². All images are
/// colourised once, off the UI thread, when a field is shown; playing only swaps
/// precomputed images, so the animation never blocks the UI thread.
/// </summary>
public partial class FdtdFieldViewModel : ObservableObject
{
    /// <summary>Version of the selected setup inputs, used to reject obsolete previews.</summary>
    public int PreviewRevision { get; private set; }
    /// <summary>Setup annotations are enabled by default for inspection.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSetupDetails))]
    private bool _showSetup = true;
    /// <summary>Solver-built setup currently displayed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasContent), nameof(HasSetup), nameof(CellSizeText), nameof(SetupHints), nameof(ShowSetupDetails))]
    private FdtdSetup? _setup;
    /// <summary>Geometry for a pre-run preview.</summary>
    [ObservableProperty] private IReadOnlyList<FdtdPolygon> _previewOutline = Array.Empty<FdtdPolygon>();
    /// <summary>Whether a field or a setup preview is available.</summary>
    public bool HasContent => HasField || HasSetup;
    /// <summary>Whether solver setup is available.</summary>
    public bool HasSetup => Setup != null;
    /// <summary>Legend and hints follow the overlay visibility for clean field views.</summary>
    public bool ShowSetupDetails => HasSetup && ShowSetup;
    /// <summary>Full simulated dimensions, including absorbing boundaries.</summary>
    public string CellSizeText => Setup is not { } s ? string.Empty :
        string.Format(CultureInfo.CurrentCulture, Translate("FdtdSetup.CellSize"),
            s.CellMax[0] - s.CellMin[0], s.CellMax[1] - s.CellMin[1], s.CellMax[2] - s.CellMin[2]);
    /// <summary>Geometric hints in the current UI language.</summary>
    public string SetupHints => Setup == null ? string.Empty : string.Join("\n",
        Setup.Hints().Select(h => string.Format(Translate("FdtdSetup." + h.Kind), h.Port)));

    /// <summary>Shows geometry without inventing field samples or touching stored results.</summary>
    public void ShowPreview(FdtdSetup setup, IReadOnlyList<FdtdPolygon> outline, string label)
    {
        ++_loadGeneration;
        IsPlaying = false;
        Clear();
        // A volume clears synchronously; the previous run's 3D section must not sit under a setup.
        _ = VolumeView.ShowAsync(null, Array.Empty<FdtdPolygon>());
        Setup = setup;
        PreviewOutline = outline;
        SourceText = label + " · " + Translate(setup.Is3D ? "FdtdSetup.CorePlane" : "FdtdSetup.Preview");
    }

    /// <summary>Invalidates a pre-run preview when configuration changes.</summary>
    public void ClearPreview()
    {
        PreviewRevision++;
        if (HasField) return;
        Setup = null;
        PreviewOutline = Array.Empty<FdtdPolygon>();
    }

    private IReadOnlyList<FdtdFieldImage> _intensityImages = Array.Empty<FdtdFieldImage>();
    private IReadOnlyList<FdtdFieldImage> _frameImages = Array.Empty<FdtdFieldImage>();
    private int _loadGeneration;

    /// <summary>Optional field extraction failed while the S-parameters remain usable.</summary>
    [ObservableProperty]
    private bool _isUnavailable;

    /// <summary>The field shown, or null when the component has none yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasContent), nameof(HasField), nameof(HasAnimation), nameof(FrameCount), nameof(IsTidy3d), nameof(LastFrameIndex))]
    private FdtdFieldData? _field;

    /// <summary>Index into <see cref="WavelengthLabels"/> of the heat map shown.</summary>
    [ObservableProperty]
    private int _selectedWavelengthIndex;

    /// <summary>True while the animation runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayPauseLabel))]
    private bool _isPlaying;

    /// <summary>True when the time animation is shown instead of the |E|² heat map.</summary>
    [ObservableProperty]
    private bool _showAnimation;

    /// <summary>Animation frame shown (0-based).</summary>
    [ObservableProperty]
    private int _frameIndex;

    /// <summary>Image currently drawn under the outline.</summary>
    [ObservableProperty]
    private FdtdFieldImage? _currentImage;

    /// <summary>Origin and storage line, e.g. "Meep 2D · excited port o1 · 127×127 px".</summary>
    [ObservableProperty]
    private string _sourceText = string.Empty;

    /// <summary>Physics-check sentence, empty when the field carries no port power.</summary>
    [ObservableProperty]
    private string _powerCheckText = string.Empty;

    /// <summary>True when the physics check passed (drives the success/warning style).</summary>
    [ObservableProperty]
    private bool _powerCheckAgrees;

    /// <summary>Note about light outside the fundamental mode, empty when there is none.</summary>
    [ObservableProperty]
    private string _nonFundamentalText = string.Empty;

    /// <summary>Caption of the current animation frame (time step and field component).</summary>
    [ObservableProperty]
    private string _frameText = string.Empty;

    /// <summary>Slice and 3D view of a 3D run's volume (empty for 2D fields).</summary>
    public FdtdVolumeViewModel VolumeView { get; } = new();

    /// <summary>Wavelengths of the heat maps, e.g. "1550 nm".</summary>
    public ObservableCollection<string> WavelengthLabels { get; } = new();

    /// <summary>True when a field is loaded.</summary>
    public bool HasField => Field != null;

    /// <summary>Whether the field uses the Tidy3D mode-power convention.</summary>
    public bool IsTidy3d => Field?.SourceLabel == "Tidy3D 3D";

    /// <summary>Whether time snapshots are available.</summary>
    public bool HasAnimation => Field?.Frames.Count > 0;

    /// <summary>Number of animation frames.</summary>
    public int FrameCount => Field?.Frames.Count ?? 0;

    /// <summary>Last seekable frame index.</summary>
    public int LastFrameIndex => Math.Max(0, FrameCount - 1);

    /// <summary>True when a physics-check sentence is shown.</summary>
    public bool HasPowerCheck => PowerCheckText.Length > 0;

    /// <summary>True when the non-fundamental-power note is shown.</summary>
    public bool HasNonFundamentalNote => NonFundamentalText.Length > 0;

    /// <summary>Caption of the play/pause button.</summary>
    public string PlayPauseLabel => Translate(IsPlaying ? "FieldView.Pause" : "FieldView.Play");

    /// <summary>
    /// Shows <paramref name="field"/>: colourises every map on a worker thread, then swaps
    /// them in. A newer call supersedes an older one still colourising.
    /// </summary>
    /// <param name="field">Field to show, or null to clear the view.</param>
    /// <param name="check">Physics check of the field against its run's S-matrix, if known.</param>
    /// <param name="storedBytes">Size of the stored field file, or null when not stored.</param>
    public async Task ShowAsync(FdtdFieldData? field, FdtdFieldPowerCheckResult? check, int? storedBytes = null)
    {
        IsUnavailable = false;
        var generation = ++_loadGeneration;
        IsPlaying = false;
        if (field == null)
        {
            Clear();
            await VolumeView.ShowAsync(null, Array.Empty<CAP_Core.Solvers.Fdtd.FdtdPolygon>());
            return;
        }

        var (intensity, frames) = await Task.Run(() => Colourise(field)).ConfigureAwait(true);
        if (generation != _loadGeneration)
            return;

        _intensityImages = intensity;
        _frameImages = frames;
        Field = field;
        Setup = field.Setup;
        PreviewOutline = Array.Empty<FdtdPolygon>();
        FillWavelengths(field);
        SourceText = BuildSourceText(field, storedBytes);
        ApplyCheck(check);
        FrameIndex = 0;
        ShowAnimation = false;
        SelectedWavelengthIndex = field.Wavelengths.Count / 2;
        UpdateImage();
        await VolumeView.ShowAsync(field.Volume, field.Outline);
    }

    /// <summary>Advances the animation by one frame while playing; called by the view's timer.</summary>
    public void Tick()
    {
        if (!IsPlaying || _frameImages.Count == 0)
            return;
        FrameIndex = (FrameIndex + 1) % _frameImages.Count;
    }

    /// <summary>Starts or pauses the animation (starting switches to the animation view).</summary>
    [RelayCommand]
    private void TogglePlay()
    {
        if (!HasAnimation)
            return;
        if (!IsPlaying)
            ShowAnimation = true;
        IsPlaying = !IsPlaying;
    }

    [RelayCommand]
    private void StepFrame()
    {
        if (!HasAnimation) return;
        IsPlaying = false;
        ShowAnimation = true;
        FrameIndex = (FrameIndex + 1) % FrameCount;
    }

    /// <summary>Shows the steady-state |E|² heat map (pauses the animation).</summary>
    [RelayCommand]
    private void ShowHeatMap()
    {
        IsPlaying = false;
        ShowAnimation = false;
    }

    partial void OnSelectedWavelengthIndexChanged(int value)
    {
        if (value < 0)
            return;
        IsPlaying = false;
        ShowAnimation = false;
        UpdateImage();
    }

    partial void OnShowAnimationChanged(bool value) => UpdateImage();

    partial void OnFrameIndexChanged(int value)
    {
        if (HasAnimation) ShowAnimation = true;
        UpdateImage();
    }

    partial void OnPowerCheckTextChanged(string value) => OnPropertyChanged(nameof(HasPowerCheck));

    partial void OnNonFundamentalTextChanged(string value) => OnPropertyChanged(nameof(HasNonFundamentalNote));

    private void UpdateImage()
    {
        if (Field == null)
            return;
        if (ShowAnimation && _frameImages.Count > 0)
        {
            var index = Math.Clamp(FrameIndex, 0, _frameImages.Count - 1);
            CurrentImage = _frameImages[index];
            const double secondsToPicoseconds = 1e12;
            const double micrometresPerPicosecond = 299.792458;
            var timePs = Field.FrameTimeUnit == "s"
                ? Field.FrameTimes[index] * secondsToPicoseconds
                : Field.FrameTimes[index] / micrometresPerPicosecond;
            var quantity = Field.SnapshotComponent == "Hz"
                ? Translate("FieldView.MagneticComponent") : Field.SnapshotComponent;
            FrameText = string.Format(CultureInfo.CurrentCulture, Translate("FieldView.PhysicalFrame"),
                index + 1, _frameImages.Count, quantity, timePs);
            return;
        }
        if (_intensityImages.Count == 0)
            return;
        CurrentImage = _intensityImages[Math.Clamp(SelectedWavelengthIndex, 0, _intensityImages.Count - 1)];
        FrameText = string.Empty;
    }

    private void Clear()
    {
        _intensityImages = Array.Empty<FdtdFieldImage>();
        _frameImages = Array.Empty<FdtdFieldImage>();
        Field = null;
        Setup = null;
        PreviewOutline = Array.Empty<FdtdPolygon>();
        WavelengthLabels.Clear();
        CurrentImage = null;
        SourceText = PowerCheckText = NonFundamentalText = FrameText = string.Empty;
    }

    private void FillWavelengths(FdtdFieldData field)
    {
        WavelengthLabels.Clear();
        foreach (var um in field.Wavelengths)
            WavelengthLabels.Add(string.Format(CultureInfo.InvariantCulture, "{0:0} nm", um * 1000));
    }

    private void ApplyCheck(FdtdFieldPowerCheckResult? check)
    {
        PowerCheckText = check == null ? string.Empty : FdtdFieldCheckText.Describe(check);
        PowerCheckAgrees = check?.Agrees == true;
        NonFundamentalText = check?.HasNonFundamentalPower == true ? FdtdFieldCheckText.NonFundamental(check) : string.Empty;
    }

    private static (IReadOnlyList<FdtdFieldImage>, IReadOnlyList<FdtdFieldImage>) Colourise(FdtdFieldData field) =>
        (field.Intensity.Select(m => FdtdFieldColorMap.Intensity(m, field.Width, field.Height)).ToList(),
         field.Frames.Select(m => FdtdFieldColorMap.Signed(m, field.Width, field.Height)).ToList());

    private static string BuildSourceText(FdtdFieldData field, int? storedBytes)
    {
        var text = string.Format(CultureInfo.CurrentCulture, Translate("FieldView.Source"),
            field.SourceLabel, field.ExcitedPort, field.Width, field.Height);
        if (field.SliceZ is { } z)
            text += string.Format(CultureInfo.CurrentCulture, Translate("FieldView.SliceZ"), z);
        return storedBytes is { } bytes
            ? text + string.Format(CultureInfo.CurrentCulture, Translate("FieldView.Stored"), Math.Max(1, bytes / 1024))
            : text;
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}
