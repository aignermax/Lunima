using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;

namespace CAP.Avalonia.Controls.FieldView;

/// <summary>
/// Field view of the component FDTD dialog. Owns the animation clock: a dispatcher timer
/// that runs only while the panel is on screen and the view model is playing, and per
/// tick only swaps a precomputed image (see <see cref="FdtdFieldViewModel.Tick"/>).
/// </summary>
public partial class FdtdFieldPanel : UserControl
{
    /// <summary>Time between animation frames (~12 frames per second).</summary>
    public static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(80);

    private readonly DispatcherTimer _timer = new() { Interval = FrameInterval };
    private FdtdFieldViewModel? _viewModel;
    private bool _isAttached;

    /// <summary>Initializes the panel.</summary>
    public FdtdFieldPanel()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => _viewModel?.Tick();
    }

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel != null)
            _viewModel.PropertyChanged -= OnViewModelChanged;
        _viewModel = DataContext as FdtdFieldViewModel;
        if (_viewModel != null)
            _viewModel.PropertyChanged += OnViewModelChanged;
        UpdateTimer();
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        UpdateTimer();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _isAttached = false;
        UpdateTimer();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FdtdFieldViewModel.IsPlaying))
            UpdateTimer();
    }

    private void UpdateTimer()
    {
        if (_isAttached && _viewModel?.IsPlaying == true)
            _timer.Start();
        else
            _timer.Stop();
    }
}
