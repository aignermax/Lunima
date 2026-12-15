using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Controls;
using CAP.Avalonia.Services.Localization;
using Xunit;

namespace UnitTests.UI;

/// <summary>Canvas language notifications may arrive outside the rendering thread.</summary>
[Collection("LocalizationSingleton")]
public sealed class CanvasLocalizationThreadTests
{
    [AvaloniaFact]
    public async Task BackgroundLanguageChange_WithRenderedCanvas_DoesNotInvalidateOffThread()
    {
        var localization = LocalizationService.Instance;
        var originalLanguage = localization.ActiveLanguageCode;
        var window = new Window { Width = 200, Height = 200, Content = new DesignCanvas() };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            await Task.Run(() => localization.SetLanguage(originalLanguage == "de" ? "en" : "de"));
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        finally
        {
            window.Close();
            localization.SetLanguage(originalLanguage);
        }
    }
}
