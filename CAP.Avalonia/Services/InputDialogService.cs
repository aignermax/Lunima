using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Layout;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Views.Shell.Hosting;

namespace CAP.Avalonia.Services;

/// <summary>
/// Text-input dialogs shown through the editor shell's dialog presenter: a window on the desktop,
/// an in-page frame in the browser.
/// </summary>
public class InputDialogService : IInputDialogService
{
    private const double DialogWidth = 400;
    private const double ButtonMinWidth = 80;
    private static readonly Thickness ContentMargin = new(20);
    private static readonly Thickness LabelMargin = new(0, 10, 0, 5);
    private static readonly Thickness ButtonRowMargin = new(0, 20, 0, 0);
    private readonly ShellDialogHost? _host;

    /// <summary>Creates the service; without a <paramref name="host"/> it uses the desktop main window.</summary>
    public InputDialogService(ShellDialogHost? host = null) => _host = host;

    /// <summary>
    /// Shows a single-field input dialog and returns the entered text, or <c>null</c> when cancelled.
    /// </summary>
    public async Task<string?> ShowInputDialogAsync(
        string title,
        string prompt,
        string? defaultValue = null)
    {
        var result = await ShowMultiInputDialogAsync(
            title,
            (prompt, defaultValue ?? ""));

        return result?[prompt];
    }

    /// <summary>
    /// Shows a dialog with one text field per entry; returns the values keyed by label, or
    /// <c>null</c> when cancelled or no presenter is available.
    /// </summary>
    public async Task<Dictionary<string, string>?> ShowMultiInputDialogAsync(
        string title,
        params (string label, string defaultValue)[] fields)
    {
        var presenter = _host?.Resolve() ?? WindowDialogPresenter.ForMainWindow();
        if (presenter == null)
            return null;

        var panel = new StackPanel { Margin = ContentMargin };
        var textBoxes = new List<TextBox>();
        foreach (var (label, defaultValue) in fields)
        {
            panel.Children.Add(new TextBlock { Text = label, Margin = LabelMargin });
            var textBox = new TextBox
            {
                Text = defaultValue,
                Watermark = string.Format(LocalizationService.Instance.Translate("Dialog.EnterWatermark"), label.ToLower()),
            };
            textBoxes.Add(textBox);
            panel.Children.Add(textBox);
        }

        var confirmed = false;
        var okButton = CreateButton("Common.Ok");
        okButton.IsDefault = true;
        okButton.Classes.Add("primary");
        var cancelButton = CreateButton("Common.Cancel");
        cancelButton.IsCancel = true;
        okButton.Click += (_, _) => { confirmed = true; ShellDialogs.Close(okButton); };
        cancelButton.Click += (_, _) => ShellDialogs.Close(cancelButton);
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = ButtonRowMargin,
            Spacing = 10,
            Children = { okButton, cancelButton },
        });

        var first = textBoxes.FirstOrDefault();
        if (first != null)
            first.AttachedToVisualTree += (_, _) => first.SelectAll();
        await presenter.ShowModalAsync(new ShellDialogRequest(title, panel) { Width = DialogWidth, InitialFocus = first });

        if (!confirmed)
            return null;
        var results = new Dictionary<string, string>();
        for (var i = 0; i < fields.Length; i++)
            results[fields[i].label] = textBoxes[i].Text ?? "";
        return results;
    }

    private static Button CreateButton(string labelKey) => new()
    {
        Content = LocalizationService.Instance.Translate(labelKey),
        MinWidth = ButtonMinWidth,
        HorizontalContentAlignment = HorizontalAlignment.Center,
    };
}
