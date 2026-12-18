using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using CAP.Avalonia.Controls;
using CAP.Avalonia.ViewModels.Process.DieProcessBadge;

namespace CAP.Avalonia.Views.Process;

/// <summary>
/// Canvas overlay holding the "Choose process" badge of a die without a fabrication process.
/// After every frame of the design canvas it re-anchors the badge to the die, so the badge
/// moves and zooms with it; the process choice opens as a flyout from the badge and closes on
/// Escape or a click outside without choosing.
/// </summary>
public partial class DieProcessBadgeLayer : UserControl
{
    private DesignCanvas? _canvas;
    private DieProcessBadgeViewModel? _viewModel;
    private bool _refreshQueued;

    /// <summary>Creates the layer.</summary>
    public DieProcessBadgeLayer()
    {
        InitializeComponent();
    }

    /// <summary>The flyout with the process choice (for tests and the shell).</summary>
    public Flyout ChoiceFlyout => (Flyout)DieProcessBadge.Flyout!;

    /// <summary>Follows <paramref name="canvas"/>: the badge is re-anchored after each of its frames.</summary>
    public void Attach(DesignCanvas canvas)
    {
        Detach();
        _canvas = canvas;
        canvas.FrameRendered += OnCanvasFrame;
    }

    /// <summary>Stops following the canvas.</summary>
    public void Detach()
    {
        if (_canvas != null)
            _canvas.FrameRendered -= OnCanvasFrame;
        _canvas = null;
    }

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel != null)
            _viewModel.PropertyChanged -= OnViewModelChanged;
        _viewModel = DataContext as DieProcessBadgeViewModel;
        if (_viewModel != null)
            _viewModel.PropertyChanged += OnViewModelChanged;
    }

    // Layout must not change inside the canvas's render pass: re-anchor right after it. Without a
    // pending choice there is nothing to anchor (closing the choice hides the badge on its own).
    private void OnCanvasFrame(object? sender, EventArgs e)
    {
        if (_refreshQueued || _viewModel?.Prompt.IsOpen != true)
            return;
        _refreshQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _refreshQueued = false;
            if (_canvas != null)
                _viewModel?.Refresh(_canvas.Zoom);
        });
    }

    // A choice made or withdrawn elsewhere takes the badge away; its flyout goes with it.
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DieProcessBadgeViewModel.IsVisible) && _viewModel?.IsVisible == false)
            ChoiceFlyout.Hide();
    }

    private void OnChoiceOpened(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => ProcessChoice.FocusChoices());
}
