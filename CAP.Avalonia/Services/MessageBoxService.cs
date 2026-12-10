using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Layout;
using global::Avalonia.Media;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Views.Shell.Hosting;

namespace CAP.Avalonia.Services;

/// <summary>
/// Message boxes shown through the editor shell's dialog presenter: a window on the desktop, an
/// in-page frame in the browser.
/// </summary>
public class MessageBoxService : IMessageBoxService
{
    private const double SavePromptWidth = 450;
    private const double ChoicePromptWidth = 480;
    private const double ButtonMinWidth = 90;
    private const double ButtonMinHeight = 32;
    private const double MessageFontSize = 14;
    private const int NoChoice = -1;
    private static readonly Thickness ContentMargin = new(20);
    private static readonly Thickness MessageMargin = new(0, 10, 0, 20);
    private static readonly Thickness ButtonPadding = new(12, 6);
    private readonly IShellDialogPresenter? _presenter;

    /// <summary>
    /// Creates the service. Without a <paramref name="presenter"/> it shows its dialogs over the
    /// desktop main window, which is what callers outside the shell (tool windows) rely on.
    /// </summary>
    public MessageBoxService(IShellDialogPresenter? presenter = null) => _presenter = presenter;

    /// <summary>
    /// Shows a confirmation dialog with Save/Don't Save/Cancel options.
    /// </summary>
    public async Task<SavePromptResult> ShowSavePromptAsync(string message, string title)
    {
        var labels = new[] { Translate("Common.Save"), Translate("Dialog.DontSave"), Translate("Common.Cancel") };
        var choice = await ShowAsync(message, title, labels, SavePromptWidth, HorizontalAlignment.Center);
        return choice switch
        {
            0 => SavePromptResult.Save,
            1 => SavePromptResult.DontSave,
            _ => SavePromptResult.Cancel,
        };
    }

    /// <inheritdoc/>
    public Task<int> ShowChoicePromptAsync(string message, string title, IReadOnlyList<string> buttonLabels) =>
        ShowAsync(message, title, buttonLabels, ChoicePromptWidth, HorizontalAlignment.Right);

    private async Task<int> ShowAsync(string message, string title, IReadOnlyList<string> labels, double width,
        HorizontalAlignment buttonAlignment)
    {
        var presenter = _presenter ?? WindowDialogPresenter.ForMainWindow();
        if (presenter == null)
            return NoChoice;
        var result = NoChoice;
        var (content, defaultButton) = BuildChoiceContent(message, labels, index => result = index, buttonAlignment);
        await presenter.ShowModalAsync(new ShellDialogRequest(title, content) { Width = width, InitialFocus = defaultButton });
        return result;
    }

    /// <summary>
    /// Builds the message and one button per label; a click reports the button index to
    /// <paramref name="onChoice"/> and closes the hosting dialog. The first button is the default.
    /// Separate so headless screenshot tests render the real content.
    /// </summary>
    internal static (Control Content, Button? DefaultButton) BuildChoiceContent(string message,
        IReadOnlyList<string> buttonLabels, Action<int> onChoice, HorizontalAlignment buttonAlignment)
    {
        var panel = new StackPanel { Margin = ContentMargin };
        panel.Children.Add(new TextBlock
        {
            Text = message,
            Margin = MessageMargin,
            TextWrapping = TextWrapping.Wrap,
            FontSize = MessageFontSize,
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = buttonAlignment, Spacing = 10 };
        for (var i = 0; i < buttonLabels.Count; i++)
            buttons.Children.Add(CreateButton(buttonLabels[i], i, onChoice));
        panel.Children.Add(buttons);
        return (panel, buttons.Children.OfType<Button>().FirstOrDefault());
    }

    private static Button CreateButton(string label, int index, Action<int> onChoice)
    {
        var button = new Button
        {
            Content = label,
            MinWidth = ButtonMinWidth,
            MinHeight = ButtonMinHeight,
            Padding = ButtonPadding,
            VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        if (index == 0)
            button.Classes.Add("primary");
        button.Click += (_, _) =>
        {
            onChoice(index);
            ShellDialogs.Close(button);
        };
        return button;
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}
