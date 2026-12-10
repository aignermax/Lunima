using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace CAP.Avalonia.Views.Shell.Hosting;

/// <summary>
/// Browser presenter: dialogs are <see cref="InPageWindowFrame"/>s on a layer above the editor.
/// A modal dialog dims the editor and blocks it until closed; modeless ones float above it.
/// </summary>
public sealed class InPageDialogPresenter : IShellDialogPresenter
{
    private const string ScrimBrushKey = "Brush.Scrim";
    private readonly Panel _layer;
    private readonly Canvas _modeless = new();

    /// <summary>Uses <paramref name="layer"/>, a panel spanning the editor, for every dialog.</summary>
    public InPageDialogPresenter(Panel layer)
    {
        _layer = layer;
        _layer.Children.Add(_modeless);
    }

    /// <summary>Closes every open frame, completing the modal ones; used when the shell goes away.</summary>
    public void CloseAll()
    {
        foreach (var frame in OpenFrames.ToList())
            frame.Close();
    }

    /// <summary>The frames currently shown, topmost last.</summary>
    public IEnumerable<InPageWindowFrame> OpenFrames =>
        _layer.GetLogicalDescendants().OfType<InPageWindowFrame>();

    /// <inheritdoc />
    public Task ShowModalAsync(ShellDialogRequest request)
    {
        var frame = new InPageWindowFrame(request);
        var canvas = new Canvas { Children = { frame } };
        var modal = new Panel { Children = { CreateScrim(), canvas } };
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var previousFocus = TopLevel.GetTopLevel(_layer)?.FocusManager?.GetFocusedElement();
        frame.Closed += (_, _) =>
        {
            _layer.Children.Remove(modal);
            previousFocus?.Focus();
            closed.TrySetResult();
        };
        _layer.Children.Add(modal);
        return closed.Task;
    }

    /// <inheritdoc />
    public void ShowModeless(ShellDialogRequest request)
    {
        var frame = new InPageWindowFrame(request);
        frame.Closed += (_, _) => _modeless.Children.Remove(frame);
        _modeless.Children.Add(frame);
    }

    private Control CreateScrim()
    {
        var scrim = new Rectangle();
        scrim.Fill = _layer.TryFindResource(ScrimBrushKey, out var brush) && brush is IBrush fill
            ? fill
            : Brushes.Transparent;
        return scrim;
    }
}
