using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Home;
using CAP.Avalonia.Views;
using Shouldly;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// The Home card has a fixed width, so its primary-action buttons must fit inside it in
/// every shipped language — including the full-width rows of the "Learn Lunima" tour
/// list, whose long German labels ("Beim Rechnen zusehen") previously wrapped the tour
/// buttons across three rows (issue #1301).
/// </summary>
public class HomePrimaryActionsFitCardTests
{
    private const double WindowWidth = 900;
    private const double WindowHeight = 720;

    [AvaloniaTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("ja")]
    [InlineData("zh-Hans")]
    public void PrimaryActionButtons_StayInsideTheCard(string languageCode)
    {
        var preferencesPath = Path.Combine(Path.GetTempPath(), $"home-fit-prefs-{Guid.NewGuid():N}.json");
        LocalizationService.Instance.SetLanguage(languageCode);
        try
        {
            var preferences = new UserPreferencesService(preferencesPath);
            var home = new HomeViewModel(new RecentProjectsService(preferences), preferences, new ExampleDesignsService(new CAP.Avalonia.Services.FileExampleCatalog()));
            var window = new Window { Width = WindowWidth, Height = WindowHeight, Content = new HomeView { DataContext = home } };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var card = window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "HomeCard");
            var contentRight = card.Bounds.Width - card.Padding.Right;
            // The corner X sits in the card's padding on purpose; it only has to stay on the card.
            var close = card.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "HomeCloseButton");
            var closeOrigin = close.TranslatePoint(new Point(0, 0), card)!.Value;
            (closeOrigin.Y >= 0 && closeOrigin.X + close.Bounds.Width <= card.Bounds.Width).ShouldBeTrue(
                $"[{languageCode}] the close button must stay on the card");
            var buttons = card.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Command != null && !ReferenceEquals(b, close)).ToList();
            buttons.Count.ShouldBeGreaterThanOrEqualTo(4, "the card shows New, Open and the Learn-Lunima tour rows");
            foreach (var button in buttons)
            {
                var origin = button.TranslatePoint(new Point(0, 0), card)!.Value;
                var right = origin.X + button.Bounds.Width;
                (origin.X >= card.Padding.Left && right <= contentRight).ShouldBeTrue(
                    $"[{languageCode}] button '{ButtonLabel(button)}' spans x={origin.X:0}..{right:0} " +
                    $"but the card content ends at {contentRight:0}");
            }
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            LocalizationService.Instance.SetLanguage(SupportedLanguage.English.Code);
            if (File.Exists(preferencesPath))
                File.Delete(preferencesPath);
        }
    }

    private static string ButtonLabel(Button button) =>
        string.Join(" ", button.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
}
