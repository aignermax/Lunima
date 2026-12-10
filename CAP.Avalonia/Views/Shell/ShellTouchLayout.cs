using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.ViewModels.Shell;

namespace CAP.Avalonia.Views.Shell;

/// <summary>
/// Feeds the shell's size and the current input kind (touch or mouse) into <see cref="CompactLayoutViewModel"/> and applies
/// its touch mode to the toolbar button size resource. Picking a library template in the compact
/// layout closes the library so the canvas is free for placing it.
/// </summary>
internal sealed class ShellTouchLayout
{
    private const string ToolbarButtonSizeKey = "ToolbarButtonSize";

    private readonly Control _shell;
    private readonly Control _resourceRoot;
    private readonly MainViewModel _vm;

    private ShellTouchLayout(Control shell, Control resourceRoot, MainViewModel vm) =>
        (_shell, _resourceRoot, _vm) = (shell, resourceRoot, vm);

    /// <summary>Wires the shell; <paramref name="resourceRoot"/> receives the touch-sized toolbar resource.</summary>
    public static void Attach(Control shell, Control resourceRoot, MainViewModel vm)
    {
        var layout = new ShellTouchLayout(shell, resourceRoot, vm);
        shell.SizeChanged += (_, e) => vm.CompactLayout.UpdateViewport(e.NewSize);
        shell.AddHandler(InputElement.PointerPressedEvent, layout.OnPointerPressed,
            RoutingStrategies.Tunnel, handledEventsToo: true);
        vm.CompactLayout.PropertyChanged += layout.OnLayoutChanged;
        vm.CanvasInteraction.PropertyChanged += layout.OnInteractionChanged;
        vm.CompactLayout.UpdateViewport(shell.Bounds.Size);
        layout.ApplyTouchMode();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Pointer.Type == PointerType.Touch)
            _vm.CompactLayout.NoteTouchInput();
        else if (e.Pointer.Type == PointerType.Mouse)
            _vm.CompactLayout.NoteMouseInput();
    }

    private void OnLayoutChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CompactLayoutViewModel.IsTouchMode))
            ApplyTouchMode();
    }

    private void OnInteractionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(CanvasInteractionViewModel.SelectedTemplate)
            or nameof(CanvasInteractionViewModel.SelectedGroupTemplate)))
            return;
        if (_vm.CanvasInteraction.SelectedTemplate != null || _vm.CanvasInteraction.SelectedGroupTemplate != null)
            _vm.CompactLayout.CloseLibraryAfterPick();
    }

    private void ApplyTouchMode()
    {
        if (_vm.CompactLayout.IsTouchMode)
            _resourceRoot.Resources[ToolbarButtonSizeKey] = CompactLayoutViewModel.TouchToolbarButtonSize;
        else
            _resourceRoot.Resources.Remove(ToolbarButtonSizeKey);
        _shell.InvalidateMeasure();
    }
}
