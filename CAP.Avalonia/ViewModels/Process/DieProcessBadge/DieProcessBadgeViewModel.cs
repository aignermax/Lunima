using System.ComponentModel;
using Avalonia.Threading;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Commands.Dies;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Process;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.Process.DieProcessBadge;

/// <summary>
/// The "Choose process" badge on a die that has no fabrication process yet. It sits on the die
/// in the canvas (so it moves and zooms with it), opens the process choice anchored to that die,
/// and shows a short hint there when a placement onto the die is refused. Nothing else on the
/// canvas is blocked: panning, zooming, selecting other dies and the library stay free.
/// </summary>
public partial class DieProcessBadgeViewModel : ObservableObject, IDisposable
{
    /// <summary>Gap between the die's top-left corner and the badge, in screen pixels.</summary>
    public const double InsetPx = 10.0;

    /// <summary>How long the refusal hint stays next to the badge.</summary>
    public static readonly TimeSpan HintVisibleFor = TimeSpan.FromSeconds(4);

    private readonly DesignCanvasViewModel _canvas;
    private readonly CommandManager _commands;
    private double _zoom = 1.0;
    private IDisposable? _hintTimeout;

    /// <summary>Creates the badge over the canvas and the pending process choice.</summary>
    public DieProcessBadgeViewModel(DesignCanvasViewModel canvas, CommandManager commands, DieProcessPromptViewModel prompt)
    {
        _canvas = canvas ?? throw new ArgumentNullException(nameof(canvas));
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        Prompt = prompt ?? throw new ArgumentNullException(nameof(prompt));
        Dies = new AwaitingProcessDies(canvas, prompt);
        Prompt.PropertyChanged += OnPromptChanged;
    }

    /// <summary>The pending choice; its picker is the content of the anchored flyout.</summary>
    public DieProcessPromptViewModel Prompt { get; }

    /// <summary>Which die waits for its process (also the placement lock).</summary>
    public AwaitingProcessDies Dies { get; }

    /// <summary>Called when the pending choice lost its die (e.g. it got a process in Properties).</summary>
    public Action? PendingWithoutDie { get; set; }

    /// <summary>True while a die without a process is shown and the badge sits on it.</summary>
    [ObservableProperty] private bool _isVisible;

    /// <summary>Badge position over the canvas control, in screen pixels.</summary>
    [ObservableProperty] private double _left;

    /// <summary>Badge position over the canvas control, in screen pixels.</summary>
    [ObservableProperty] private double _top;

    /// <summary>True while the refusal hint ("choose a process first") shows under the badge.</summary>
    [ObservableProperty] private bool _isHintVisible;

    /// <summary>The refusal hint text.</summary>
    [ObservableProperty] private string _hintText = "";

    /// <summary>
    /// Places the badge on the awaiting die for the canvas drawn at <paramref name="zoom"/>
    /// (screen px per µm); called by the view after every canvas frame.
    /// </summary>
    public void Refresh(double zoom)
    {
        if (zoom > 0)
            _zoom = zoom;
        var outline = Dies.BadgeOutline();
        IsVisible = outline != null;
        if (outline is not { } o)
        {
            IsHintVisible = false;
            return;
        }
        Left = o.X * _zoom + _canvas.PanX + InsetPx;
        Top = o.Y * _zoom + _canvas.PanY + InsetPx;
    }

    /// <summary>Shows <paramref name="reason"/> at the die when it is this badge's placement lock.</summary>
    public void ShowRefusalHint(string reason)
    {
        if (!IsVisible || reason != Prompt.PlacementBlockReason)
            return;
        HintText = reason;
        IsHintVisible = true;
        _hintTimeout?.Dispose();
        _hintTimeout = DispatcherTimer.RunOnce(() => IsHintVisible = false, HintVisibleFor);
    }

    /// <summary>
    /// Gives the chosen process to "Die 1" when the chip already became a die of an assembly
    /// (one undo step); a single-die design takes it as the design process instead.
    /// </summary>
    public void ApplyToAwaitingDie(ActiveProcessSelection selection)
    {
        // A die without a process already is the Playground die.
        if (selection.IsPlayground || Dies.AssemblyDieWithoutProcess() is not { } die)
            return;
        var command = UpdateDieCommand.TryCreate(_canvas, die, DieState.Of(die) with { Process = selection }, out _);
        if (command != null)
            _commands.ExecuteCommand(command);
    }

    /// <summary>Withdraws a pending choice whose die got its process elsewhere or was removed.</summary>
    public void CheckPendingStillHasDie()
    {
        if (Dies.IsPendingWithoutDie)
            PendingWithoutDie?.Invoke();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Prompt.PropertyChanged -= OnPromptChanged;
        _hintTimeout?.Dispose();
        PendingWithoutDie = null;
    }

    private void OnPromptChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DieProcessPromptViewModel.IsOpen))
            return;
        Refresh(_zoom);
        // The awaiting die is drawn dashed; repaint so the frame follows the choice.
        _canvas.RepaintRequested?.Invoke();
    }
}
