using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Controls;
using CAP.Avalonia.Services.Localization;
using Shouldly;

namespace UnitTests.UI;

/// <summary>Language changes remain safe while the canvas is attached to a renderer.</summary>
public class DesignCanvasLocalizationTests
{
    /// <summary>A background language change can invalidate a visible canvas safely.</summary>
    [AvaloniaFact]
    public async Task LanguageChangeFromWorker_WithVisibleCanvas_DoesNotThrow()
    {
        var window = new Window { Width = 200, Height = 200, Content = new DesignCanvas() };
        var localization = LocalizationService.Instance;
        var originalLanguage = localization.ActiveLanguageCode;
        var targetLanguage = originalLanguage == "de" ? "en" : "de";
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            using var frame = window.CaptureRenderedFrame();
            frame.ShouldNotBeNull();
            await Task.Run(() => localization.SetLanguage(targetLanguage));
            Dispatcher.UIThread.RunJobs();
            localization.ActiveLanguageCode.ShouldBe(targetLanguage);
        }
        finally
        {
            window.Close();
            localization.SetLanguage(originalLanguage);
        }
    }
}
