using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using CAP.Avalonia.Services;
using CAP.Avalonia.Views.Shell.Hosting;
using Shouldly;
using UnitTests.UI.Flows;
using Xunit;

namespace UnitTests.UI.WebHost;

/// <summary>
/// The web app has no windows, so dialogs open as frames inside the page. These tests drive the
/// frames through real key and click input on a headless window that stands in for the page.
/// </summary>
[Collection("LocalizationSingleton")]
public class InPageDialogPresenterTests
{
    [AvaloniaFact]
    public void ShowModalAsync_CompletesWhenTheContentClosesItself()
    {
        var (window, layer, presenter) = CreatePage();
        var content = new Button { Content = "Done" };

        var shown = presenter.ShowModalAsync(new ShellDialogRequest("Title", content));
        UiInput.RunJobs();
        presenter.OpenFrames.Count().ShouldBe(1);
        shown.IsCompleted.ShouldBeFalse();

        ShellDialogs.Close(content);
        UiInput.RunJobs();

        shown.IsCompleted.ShouldBeTrue();
        presenter.OpenFrames.ShouldBeEmpty();
        layer.Children.Count.ShouldBe(1, "only the modeless layer stays");
        window.Close();
    }

    [AvaloniaFact]
    public void Enter_PressesTheDefaultButton_EvenWhileATextBoxHasFocus()
    {
        var (window, _, presenter) = CreatePage();
        var box = new TextBox();
        var ok = new Button { Content = "OK", IsDefault = true };
        var pressed = false;
        ok.Click += (_, _) => { pressed = true; ShellDialogs.Close(ok); };
        var shown = presenter.ShowModalAsync(new ShellDialogRequest("Name", new StackPanel { Children = { box, ok } })
        {
            InitialFocus = box,
        });
        UiInput.RunJobs();
        box.IsFocused.ShouldBeTrue();

        UiInput.PressKey(window, Key.Enter);
        UiInput.RunJobs();

        pressed.ShouldBeTrue();
        shown.IsCompleted.ShouldBeTrue();
        window.Close();
    }

    [AvaloniaFact]
    public void Escape_ClosesTheFrame_AndDoesNotReachTheShell()
    {
        var (window, _, presenter) = CreatePage();
        var shellSawEscape = false;
        window.KeyDown += (_, e) => shellSawEscape |= e.Key == Key.Escape;
        var box = new TextBox();
        var shown = presenter.ShowModalAsync(new ShellDialogRequest("Title", box) { InitialFocus = box });
        UiInput.RunJobs();

        UiInput.PressKey(window, Key.Escape);
        UiInput.RunJobs();

        shown.IsCompleted.ShouldBeTrue();
        shellSawEscape.ShouldBeFalse();
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(Key.S, RawInputModifiers.None, false)]
    [InlineData(Key.Q, RawInputModifiers.Control | RawInputModifiers.Alt, false)]
    [InlineData(Key.G, RawInputModifiers.Control, true)]
    [InlineData(Key.F12, RawInputModifiers.None, true)]
    public void KeysFromATextBox_PassUnhandledOnlyWhenTheyMayTypeText(Key key, RawInputModifiers modifiers, bool handled)
    {
        // The browser drops the text of a key the app marks handled; command chords must still
        // stop at the frame so editor shortcuts do not fire behind it.
        var (window, _, presenter) = CreatePage();
        bool? seenHandled = null;
        window.AddHandler(InputElement.KeyDownEvent, (_, e) => seenHandled = e.Handled,
            Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        var box = new TextBox();
        _ = presenter.ShowModalAsync(new ShellDialogRequest("Name", box) { InitialFocus = box });
        UiInput.RunJobs();

        UiInput.PressKey(window, key, modifiers);

        seenHandled.ShouldBe(handled);
        window.Close();
    }

    [AvaloniaFact]
    public async Task EscapeInTheInputDialog_CancelsOnce_AndDoesNotReachTheShell()
    {
        var (window, _, presenter) = CreatePage();
        var shellSawEscape = false;
        window.KeyDown += (_, e) => shellSawEscape |= e.Key == Key.Escape;
        var input = new InputDialogService(new ShellDialogHost { Presenter = presenter });
        var answer = input.ShowInputDialogAsync("Rename", "Name", "Old");
        UiInput.RunJobs();
        UiInput.Descendants<TextBox>(presenter.OpenFrames.Single()).Single().IsFocused.ShouldBeTrue();

        UiInput.PressKey(window, Key.Escape);
        UiInput.RunJobs();

        (await answer).ShouldBeNull();
        shellSawEscape.ShouldBeFalse();
        window.Close();
    }

    [AvaloniaFact]
    public void ContentWithoutInitialFocus_FocusesItsFirstControl_SoItsOwnKeyHandlersRun()
    {
        var (window, _, presenter) = CreatePage();
        var list = new ListBox { ItemsSource = new[] { "SOI", "SiN" } };
        var contentSawEnter = false;
        var content = new Border { Child = list };
        content.KeyDown += (_, e) => contentSawEnter |= e.Key == Key.Enter;
        _ = presenter.ShowModalAsync(new ShellDialogRequest("Process", content));
        UiInput.RunJobs();

        UiInput.PressKey(window, Key.Enter);

        list.IsKeyboardFocusWithin.ShouldBeTrue();
        contentSawEnter.ShouldBeTrue();
        window.Close();
    }

    [AvaloniaFact]
    public async Task CloseAll_CompletesOpenModals_AndRestoresTheEditorFocus()
    {
        var (window, layer, presenter) = CreatePage();
        var editorBox = new TextBox();
        layer.Children.Add(editorBox);
        UiInput.RunJobs();
        editorBox.Focus().ShouldBeTrue();
        var shown = presenter.ShowModalAsync(new ShellDialogRequest("Title", new Button { Content = "OK" }));
        UiInput.RunJobs();

        presenter.CloseAll();
        UiInput.RunJobs();

        await shown;
        editorBox.IsFocused.ShouldBeTrue();
        window.Close();
    }

    [AvaloniaFact]
    public void ShowModeless_KeepsTheFrameUntilItsCloseButtonIsClicked()
    {
        var (window, _, presenter) = CreatePage();
        presenter.ShowModeless(new ShellDialogRequest("Tool", new TextBlock { Text = "content" }));
        UiInput.RunJobs();
        var frame = presenter.OpenFrames.ShouldHaveSingleItem();
        frame.Title.ShouldBe("Tool");

        var close = UiInput.Named<Button>(frame, "CloseButton").ShouldNotBeNull();
        UiInput.Click(window, close);
        UiInput.RunJobs();

        presenter.OpenFrames.ShouldBeEmpty();
        window.Close();
    }

    [AvaloniaFact]
    public async Task SavePrompt_InPage_ReturnsTheClickedChoice()
    {
        var (window, _, presenter) = CreatePage();
        var prompt = new MessageBoxService(presenter).ShowSavePromptAsync("Save changes?", "Unsaved");
        UiInput.RunJobs();
        var frame = presenter.OpenFrames.ShouldHaveSingleItem();
        var dontSave = UiInput.Descendants<Button>(frame)
            .Single(button => Equals(button.Content, CAP.Avalonia.Services.Localization.LocalizationService.Instance.Translate("Dialog.DontSave")));

        UiInput.Click(window, dontSave);
        UiInput.RunJobs();

        (await prompt).ShouldBe(SavePromptResult.DontSave);
        window.Close();
    }

    [AvaloniaFact]
    public async Task SavePrompt_ClosedWithEscape_Cancels()
    {
        var (window, _, presenter) = CreatePage();
        var prompt = new MessageBoxService(presenter).ShowSavePromptAsync("Save changes?", "Unsaved");
        UiInput.RunJobs();

        UiInput.PressKey(window, Key.Escape);
        UiInput.RunJobs();

        (await prompt).ShouldBe(SavePromptResult.Cancel);
        window.Close();
    }

    private static (Window Window, Panel Layer, InPageDialogPresenter Presenter) CreatePage()
    {
        var layer = new Panel();
        var window = new Window { Width = 1000, Height = 700, Content = layer };
        window.Show();
        UiInput.RunJobs();
        return (window, layer, new InPageDialogPresenter(layer));
    }
}
