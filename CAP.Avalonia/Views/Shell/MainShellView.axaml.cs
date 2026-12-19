using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Lifetime;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Process;
using CAP.Avalonia.Views.Dialogs;
using CAP.Avalonia.Views.Shell.DesktopOnly;
using CAP.Avalonia.Views.Shell.Hosting;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.Views.Shell;

/// <summary>
/// The complete editor surface: toolbar, library, canvas, side panels, analysis dock, tours and the
/// Home card. The desktop hosts it in <see cref="MainWindow"/>; the browser shows it as the single
/// view. Dialogs go through an <see cref="IShellDialogPresenter"/>: windows on the desktop, in-page
/// frames in the browser, where features that need a desktop window offer the desktop app instead.
/// </summary>
public partial class MainShellView : UserControl
{
    private const double ProcessSelectionWidth = 460;
    private const double ProcessSelectionHeight = 400;
    private readonly ComponentEditorHostFactory _editorHosts;
    private readonly ShellToolWindowFactory _toolWindows;
    private readonly ShellPanelDialogBindings _panelDialogs;
    private readonly ShellHostContext _host;
    private readonly CallbackBindings _bindings = new();
    private CodePane.ShellCodePane? _codePane;
    private readonly SingleInstanceWindow<RegistryBrowserWindow> _registryBrowser = new();
    private readonly SingleInstanceWindow<AiAssistantWindow> _aiAssistant = new();
    private readonly MainShellKeyboard _keyboard;
    private readonly Feedback.FeedbackShellWiring _feedback;
    private ShellFileDialogBindings? _fileDialogs;
    private IShellDialogPresenter? _dialogs;
    private DesktopOnlyGate? _desktopOnly;
    private IDisposable? _exportDialogs;
    private PdkWindowHost? _pdkWindows;
    private ComponentSettingsWindowHost? _componentSettingsWindows;
    private bool _wired;

    /// <summary>Creates the shell with the default editor hosts (designer and compatibility path).</summary>
    public MainShellView() : this(DI.DefaultMainWindowComposition.CreateEditorHosts(), new(), new(),
        DI.DefaultMainWindowComposition.CreateHostContext()) { }

    internal MainShellView(ComponentEditorHostFactory editorHosts, ShellToolWindowFactory toolWindows,
        ShellPanelDialogBindings panelDialogs, ShellHostContext host, Services.Feedback.FeedbackShellParts? feedback = null)
    {
        (_editorHosts, _toolWindows, _panelDialogs, _host) = (editorHosts, toolWindows, panelDialogs, host);
        InitializeComponent();
        _feedback = new Feedback.FeedbackShellWiring(this, Toolbar.FeedbackButton, FeedbackPanel,
            feedback ?? Services.Feedback.FeedbackShellParts.CreateStandalone(host.Urls, () => DataContext as MainViewModel, null));
        _keyboard = new MainShellKeyboard(this, DesignCanvasControl, GetActualViewportSize, _feedback.CloseOnIdleEscape);
        DieProcessBadgeLayer.Attach(DesignCanvasControl);
        Loaded += OnLoaded;
    }

    /// <summary>The desktop window hosting the shell; null in the browser, which has no windowing.</summary>
    internal Window? OwnerWindow => TopLevel.GetTopLevel(this) as Window;

    /// <summary>Deselects every group template in the library pane.</summary>
    public void ClearAllGroupSelections() => LibraryPane.ClearAllGroupSelections();

    /// <summary>
    /// Releases every callback the shell installed on its view models, dialog hosts and top level
    /// (its keyboard shortcuts included).
    /// </summary>
    internal void ReleaseBindings()
    {
        _keyboard.Detach();
        _feedback.Dispose();
        if (ReferenceEquals(_host.Dialogs.Presenter, _dialogs))
            _host.Dialogs.Presenter = null;
        (_dialogs as InPageDialogPresenter)?.CloseAll();
        _bindings.Dispose();
        _codePane?.Dispose();
        _panelDialogs.Dispose();
        _fileDialogs?.Dispose();
        _exportDialogs?.Dispose();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is { } topLevel)
            _keyboard.Attach(topLevel);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _keyboard.Detach();
        base.OnDetachedFromVisualTree(e);
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (_wired || DataContext is not MainViewModel vm)
            return;
        _wired = true;

        WireDialogs(vm);
        if (OwnerWindow is { } owner)
            WireWindowFeatures(vm, owner);
        else
            WireWindowlessFeatures(vm);
        WireViewBindings(vm);
        _feedback.Connect(vm.ErrorConsole, vm.CompactLayout);
        var maybePromptForProcess = WireInitialProcessPrompt(vm);
        ShellPanelResizing.Attach(LeftPanelGrid, LeftPanelBorder, RightPanelGrid, RightPanelBorder, vm);
        _codePane = new CodePane.ShellCodePane(EditorArea, DesignTextPaneGrid, DesignTextPaneBorder, vm, OwnerWindow);
        CodePane.CodePaneEdgeButton.Attach(CanvasOverlayHost, CodePaneOpenButton);
        ShellTouchLayout.Attach(this, WorkspaceRoot, vm);

        // Startup project — LAST, after every service/callback above is wired (dialogs, hierarchy
        // override badges). The Home card is disabled while the load is in flight.
        vm.Home.IsStartupLoadInProgress = true;
        try
        {
            await vm.Launches.OpenStartupAsync();
        }
        finally
        {
            vm.Home.IsStartupLoadInProgress = false;
        }

        // Covers the startup-load path: Home is already dismissed, but a legacy design may not
        // have restored an active process.
        maybePromptForProcess();
    }

    /// <summary>Dialogs and tool windows that need a desktop owner window.</summary>
    private void WireWindowFeatures(MainViewModel vm, Window owner)
    {
        var settingsWindows = _toolWindows.CreateSettings(owner, status => vm.StatusText = status);
        _bindings.Bind(() => vm.ShowSettingsWindowAsync, value => vm.ShowSettingsWindowAsync = value, settingsWindows.ShowAsync);
        Action openSolverSettings = () => LogSettingsNavigationFaults(
            vm.ShowSettingsWindowAsync?.Invoke(typeof(ViewModels.Settings.Tidy3dSettingsPage)), vm);
        var editors = _editorHosts.Create(owner, vm.LeftPanel, vm.Canvas, vm.FileOperations,
            component => vm.CanvasInteraction.PlacementContext.ResolveComponentPdkSource(component),
            vm.ErrorConsole, openSolverSettings);
        _pdkWindows = editors.Pdks;
        _componentSettingsWindows = editors.Settings;
        _panelDialogs.Attach(owner, vm.LeftPanel, analyzer => OpenOnaAnalyzerWindow(owner, analyzer, vm));

        _fileDialogs = new ShellFileDialogBindings(new FileDialogService(owner), vm.FileOperations, vm.GdsFactoryExport,
            vm.LeftPanel, vm.GdsImport, vm.RightPanel, vm.BottomPanel);
        _bindings.Bind(() => vm.RightPanel.OnaAnalysis.OpenWindowAsync, value => vm.RightPanel.OnaAnalysis.OpenWindowAsync = value,
            analyzer => OpenOnaAnalyzerWindow(owner, analyzer, vm));
        _exportDialogs = ExportDialogWiring.Wire(vm, owner, vm.ErrorConsole);

        _bindings.Bind(() => vm.LeftPanel.ComponentLibrary.ShowRenameDialogAsync, value => vm.LeftPanel.ComponentLibrary.ShowRenameDialogAsync = value,
            currentName => new RenameDialog(currentName).ShowDialog<string?>(owner));
        // The GDS import button ViewModel builds the dialog ViewModel; the view only wraps it in a window.
        _bindings.Bind(() => vm.GdsImport.ShowImportDialogAsync, value => vm.GdsImport.ShowImportDialogAsync = value,
            dialogVm => new GdsImportDialog { DataContext = dialogVm }.ShowDialog(owner));
        // Non-modal, like the process and ONA tool windows: the design stays editable while it is open.
        _bindings.Bind(() => vm.LeftPanel.ShowNewComponentWindowAsync, value => vm.LeftPanel.ShowNewComponentWindowAsync = value,
            editors.Editors.ShowAsync);

        _bindings.BindReference(() => vm.PdkOffsetEditor.FileDialogService,
            value => vm.PdkOffsetEditor.FileDialogService = value, new FileDialogService(owner));
        _bindings.Bind(() => vm.ShowPdkOffsetEditorRequested, value => vm.ShowPdkOffsetEditorRequested = value,
            () => new PdkOffsetEditorWindow { DataContext = vm.PdkOffsetEditor }.Show(owner));
        vm.UseInlineProcessPrompt = true;
        _bindings.Bind(() => vm.ShowProcessSelectionAsync, value => vm.ShowProcessSelectionAsync = value, async groups =>
        {
            var selection = new ProcessSelectionViewModel(groups, vm.PreselectedProcessPdkName);
            await new ProcessSelectionDialog { DataContext = selection }.ShowDialog(owner);
            return selection.Result;
        });

        // Both component context-menu entry points share one routing.
        _bindings.Bind(() => vm.LeftPanel.HierarchyPanel.OpenComponentSettings, value => vm.LeftPanel.HierarchyPanel.OpenComponentSettings = value,
            node => ShellComponentEditing.OpenEditorOrSettings(node.ComponentViewModel, node.Component, vm, _componentSettingsWindows));
        _bindings.Bind(() => vm.CanvasInteraction.OpenComponentSettings, value => vm.CanvasInteraction.OpenComponentSettings = value,
            compVm => ShellComponentEditing.OpenEditorOrSettings(compVm, compVm.Component, vm, _componentSettingsWindows));

        // Initial badge population for PDK templates (covers user-global overrides loaded from disk
        // on app start); refreshed every time the component-settings host mutates the user store.
        _componentSettingsWindows.RefreshTemplateOverrideBadges();
    }

    /// <summary>Picks the host's dialog presenter and routes the shell's message boxes through it.</summary>
    private void WireDialogs(MainViewModel vm)
    {
        _dialogs = OwnerWindow is { } owner ? new WindowDialogPresenter(owner) : new InPageDialogPresenter(InPageWindowLayer);
        _host.Dialogs.Presenter = _dialogs;
        _bindings.BindReference(() => vm.FileOperations.MessageBoxService, value => vm.FileOperations.MessageBoxService = value,
            new MessageBoxService(_dialogs));
    }

    /// <summary>
    /// The web app's counterpart of <see cref="WireWindowFeatures"/>: in-page process picker and
    /// input dialogs, the host's file bridge and notifications, and the desktop-only prompt for
    /// everything that needs a separate window or an external tool.
    /// </summary>
    private void WireWindowlessFeatures(MainViewModel vm)
    {
        var dialogs = _dialogs!;
        _desktopOnly = new DesktopOnlyGate(dialogs, _host.Urls, () => vm.FileOperations.SaveDesignAsCommand.ExecuteAsync(null),
            vm.OpenInDesktop);
        WindowlessShellWiring.Wire(vm, _bindings, _desktopOnly, _host.Input, dialogs, _toolWindows.CreateSettingsModel);
        vm.UseInlineProcessPrompt = true;
        _bindings.Bind(() => vm.ShowProcessSelectionAsync, value => vm.ShowProcessSelectionAsync = value, async groups =>
        {
            var selection = new ProcessSelectionViewModel(groups, vm.PreselectedProcessPdkName);
            var title = Services.Localization.LocalizationService.Instance.Translate("ProcessSelection.Title");
            await dialogs.ShowModalAsync(new ShellDialogRequest(title, new Process.ProcessSelectionView { DataContext = selection })
            {
                Width = ProcessSelectionWidth,
                Height = ProcessSelectionHeight,
            });
            return selection.Result;
        });
        if (_host.FileDialogs is { } files)
            _fileDialogs = new ShellFileDialogBindings(files, vm.FileOperations, vm.GdsFactoryExport,
                vm.LeftPanel, vm.GdsImport, vm.RightPanel, vm.BottomPanel);
        if (TopLevel.GetTopLevel(this) is { } topLevel)
            _panelDialogs.AttachNotifications(topLevel);
    }

    /// <summary>Bindings every host supports: clipboard, viewport geometry, console scrolling.</summary>
    private void WireViewBindings(MainViewModel vm)
    {
        _bindings.Bind(() => vm.ViewportControl.GetViewportSize, value => vm.ViewportControl.GetViewportSize = value, GetActualViewportSize);
        _bindings.Bind(() => vm.ViewportControl.GetCursorCanvasPosition, value => vm.ViewportControl.GetCursorCanvasPosition = value,
            () => DesignCanvasControl.IsPointerOver ? (DesignCanvasControl.LastCanvasPosition.X, DesignCanvasControl.LastCanvasPosition.Y) : null);

        _bindings.Bind(() => vm.RightPanel.RoutingDiagnostics.CopyToClipboard, value => vm.RightPanel.RoutingDiagnostics.CopyToClipboard = value, CopyIfAvailableAsync);
        _bindings.Bind(() => vm.RightPanel.DimensionValidator.CopyToClipboard, value => vm.RightPanel.DimensionValidator.CopyToClipboard = value, CopyIfAvailableAsync);
        _bindings.Bind(() => vm.BottomPanel.ErrorConsole.CopyToClipboard, value => vm.BottomPanel.ErrorConsole.CopyToClipboard = value, CopyIfAvailableAsync);
        _bindings.Bind(() => vm.ShareLink.CopyToClipboard, value => vm.ShareLink.CopyToClipboard = value, CopyIfAvailableAsync);
        _bindings.Bind(() => vm.Launches.ReadClipboard, value => vm.Launches.ReadClipboard = value, ReadClipboardAsync);
        _bindings.Bind(() => vm.RightPanel.Netlist.CopyToClipboard, value => vm.RightPanel.Netlist.CopyToClipboard = value, async text =>
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard ?? throw new InvalidOperationException(
                Services.Localization.LocalizationService.Instance.Translate("Netlist.ClipboardNotAvailable"));
            await clipboard.SetTextAsync(text);
        });

        // Scroll to the newest error-console entry when entries are added.
        _bindings.Observe(vm.BottomPanel.ErrorConsole, (_, args) =>
        {
            if (args.PropertyName == nameof(vm.BottomPanel.ErrorConsole.EntryCount)
                && ErrorConsoleListBox?.ItemsSource is System.Collections.IList { Count: > 0 } list)
                ErrorConsoleListBox.ScrollIntoView(list[list.Count - 1]);
        });

        _bindings.Bind(() => vm.LeftPanel.HierarchyPanel.CheckHasSMatrixOverride, value => vm.LeftPanel.HierarchyPanel.CheckHasSMatrixOverride = value,
            id => vm.FileOperations.StoredSMatrices.ContainsKey(id));
    }

    /// <summary>
    /// Prompts for the fabrication process once the Home screen is dismissed. A design opened from
    /// Home/startup restores its own active process, so only a truly fresh start still needs the
    /// picker; prompting over the Home card would be premature and redundant.
    /// </summary>
    private Action WireInitialProcessPrompt(MainViewModel vm)
    {
        var processPromptShown = false;
        void MaybePromptForInitialProcess()
        {
            if (_bindings.IsDisposed || processPromptShown || vm.Home.IsHomeVisible || vm.FileOperations.ActiveProcess != null)
                return;
            processPromptShown = true;
            global::Avalonia.Threading.Dispatcher.UIThread.Post(
                async () => { if (!_bindings.IsDisposed) await vm.PromptForInitialProcessAsync(); },
                global::Avalonia.Threading.DispatcherPriority.Background);
        }
        _bindings.Observe(vm.Home, (_, args) =>
        {
            if (args.PropertyName == nameof(vm.Home.IsHomeVisible))
                MaybePromptForInitialProcess();
        });
        return MaybePromptForInitialProcess;
    }

    private async Task CopyIfAvailableAsync(string text)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(text);
    }

    private async Task<string?> ReadClipboardAsync() =>
        TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard
            ? await global::Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(clipboard)
            : null;

    private void PdkEditProcess_Click(object? sender, RoutedEventArgs e)
    {
        if (!OfferDesktopApp(DesktopOnlyFeatures.PdkEditor))
            _pdkWindows?.EditProcess(sender, e);
    }

    private void PdkDelete_Click(object? sender, RoutedEventArgs e)
    {
        if (!OfferDesktopApp(DesktopOnlyFeatures.PdkEditor))
            _pdkWindows?.DeletePdk(sender, e);
    }

    private async void PdkCreate_Click(object? sender, RoutedEventArgs e)
    {
        if (_pdkWindows != null && OwnerWindow is { } owner)
            await _pdkWindows.CreateAsync(owner);
        else
            OfferDesktopApp(DesktopOnlyFeatures.PdkEditor);
    }

    private async void OpenModeSolverDialog_Click(object? sender, RoutedEventArgs e)
    {
        if (!_bindings.IsDisposed && OwnerWindow is { } owner)
            await _toolWindows.ShowModeSolverAsync(owner);
        else
            OfferDesktopApp(DesktopOnlyFeatures.ModeSolver);
    }

    /// <summary>
    /// Shows the desktop-only prompt when the shell runs without windows (the web app).
    /// </summary>
    /// <returns><c>true</c> when the prompt was shown and the caller must not open its window.</returns>
    private bool OfferDesktopApp(string featureKey)
    {
        if (_desktopOnly == null)
            return false;
        _desktopOnly.Show(featureKey);
        return true;
    }

    /// <summary>Opens the non-modal Component Registry browser from either entry point.</summary>
    private void OpenRegistryBrowser_Click(object? sender, RoutedEventArgs e) => OpenRegistryBrowserWindow();

    /// <summary>Opens the registry window with the library search pre-filled.</summary>
    private void OpenRegistrySearchHint_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
            return;
        vm.Registry.SearchText = vm.LeftPanel.SearchText;
        OpenRegistryBrowserWindow();
    }

    private void OpenRegistryBrowserWindow()
    {
        if (OfferDesktopApp(DesktopOnlyFeatures.Registry))
            return;
        if (OwnerWindow is { } owner && DataContext is MainViewModel vm)
            _registryBrowser.ShowOrActivate(owner, () => new RegistryBrowserWindow { DataContext = vm.Registry });
    }

    /// <summary>Opens the non-modal AI Design Assistant tool window from the toolbar.</summary>
    private void OpenAiAssistant_Click(object? sender, RoutedEventArgs e)
    {
        if (OfferDesktopApp(DesktopOnlyFeatures.AiAssistant))
            return;
        if (OwnerWindow is { } owner && DataContext is MainViewModel vm)
            _aiAssistant.ShowOrActivate(owner, () => new AiAssistantWindow { DataContext = vm });
    }

    /// <summary>Opens the "Check PDKs against Python" dialog from the Tools menu.</summary>
    private void OpenPdkResolutionCheckDialog_Click(object? sender, RoutedEventArgs e)
    {
        if (OfferDesktopApp(DesktopOnlyFeatures.PdkCheck))
            return;
        if (OwnerWindow is { } owner)
            _toolWindows.ShowPdkCheck(owner);
    }

    private void ZoomToFitButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
            return;
        var (width, height) = GetActualViewportSize();
        vm.ZoomToFit(width, height);
    }

    /// <summary>Repaints the canvas after the toolbar grid-snap toggle (the grid is drawn only while snapping).</summary>
    private void GridSnapToggle_Click(object? sender, RoutedEventArgs e) => DesignCanvasControl.InvalidateVisual();

    /// <summary>Opens the analysis dock on the Checks tab after "Check design" ran the validation.</summary>
    private void CheckDesignMenuItem_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
            vm.BottomPanel.Analysis.OpenChecks();
    }

    private async void ExportMenuItem_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ViewModels.Export.Formats.NetlistClipboardExportFormat format }
            || DataContext is not MainViewModel vm)
            return;

        // Handle activation ourselves so the command runs once and the flyout stays bound while copying.
        e.Handled = true;
        if (!format.ExportCommand.CanExecute(null)) return;
        await format.ExportCommand.ExecuteAsync(null);
        if (vm.RightPanel.Netlist.LastCopySucceeded)
            Toolbar.HideExportFlyout();
    }

    /// <summary>Opens the "Check for openEBL…" dialog: exports the design to GDS and runs openEBL's checks.</summary>
    private async void CheckOpenEblMenuItem_Click(object? sender, RoutedEventArgs e)
    {
        if (OfferDesktopApp(DesktopOnlyFeatures.OpenEbl) || OwnerWindow is not { } owner)
            return;
        var designName = DataContext is MainViewModel vm && vm.FileOperations.CurrentFilePath != null
            ? System.IO.Path.GetFileNameWithoutExtension(vm.FileOperations.CurrentFilePath)
            : null;
        await _toolWindows.ShowOpenEblAsync(owner, designName);
    }

    /// <summary>
    /// The visible canvas area independent of zoom. PanX/PanY are in canvas-local coordinates and
    /// ZoomToFit centres on <c>size / 2</c>, so the canvas bounds — not the shell's, which include the
    /// side panels — keep the first F-press centred.
    /// </summary>
    private (double Width, double Height) GetActualViewportSize()
    {
        var canvasBounds = DesignCanvasControl.Bounds;
        if (canvasBounds.Width > 0 && canvasBounds.Height > 0)
            return (canvasBounds.Width, canvasBounds.Height);
        if (Bounds.Width > 0 && Bounds.Height > 0)
            return (Bounds.Width, Bounds.Height);
        return (DefaultViewportWidth, DefaultViewportHeight);
    }

    private const double DefaultViewportWidth = 1400;
    private const double DefaultViewportHeight = 900;

    private void TemplateEditComponent_Click(object? sender, RoutedEventArgs e)
    {
        if (OfferDesktopApp(DesktopOnlyFeatures.ComponentEditor))
            return;
        if (DataContext is MainViewModel vm && sender is Control { DataContext: ComponentTemplate template })
            vm.LeftPanel.EditCustomComponentCommand.Execute(template);
    }

    /// <summary>"Delete…" in the PDK template list context menu and the inline hover ✕ button.</summary>
    private async void TemplateDeleteComponent_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && sender is Control { DataContext: ComponentTemplate template })
            await ShellComponentEditing.ConfirmAndDeleteTemplateAsync(template, vm);
    }

    /// <summary>
    /// Fire-and-forget Settings navigation with fault logging: the Tidy3D deep-link must surface a
    /// navigation crash in the error console instead of dropping it into an unobserved task fault.
    /// </summary>
    private static void LogSettingsNavigationFaults(Task? navigation, MainViewModel vm)
    {
        navigation?.ContinueWith(
            t => vm.ErrorConsole.LogError(
                $"Opening the Tidy3D settings page failed: {t.Exception?.GetBaseException().Message}",
                t.Exception?.GetBaseException()),
            TaskContinuationOptions.OnlyOnFaulted);
    }

    /// <summary>Opens a non-modal ONA Analyzer tool window bound to the given analyzer component.</summary>
    private Task OpenOnaAnalyzerWindow(Window owner, Component analyzer, MainViewModel vm) =>
        _toolWindows.ShowOnaAsync(owner, analyzer, vm.Canvas, vm.FileDialogService);
}
