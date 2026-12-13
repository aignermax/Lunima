using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Onboarding.LearningPath;
using CAP_Core.Preferences;
using Moq;
using Shouldly;

namespace UnitTests.Onboarding;

/// <summary>Language changes must refresh bound learning controls on the UI thread.</summary>
public class LearningPathLocalizationTests
{
    /// <summary>A worker-thread language change safely updates a live command binding.</summary>
    [AvaloniaFact]
    public async Task LanguageChangeFromWorker_RefreshesBoundCommandsOnUiThread()
    {
        var preferences = new Mock<ILearningPreferences>();
        preferences.Setup(p => p.GetCompletedLearningChapters()).Returns(Array.Empty<int>());
        preferences.Setup(p => p.GetLastLearningChapter()).Returns(1);
        var model = new LearningPathViewModel(preferences.Object);
        var button = new Button { Command = model.ContinueCommand };
        var localization = LocalizationService.Instance;
        var originalLanguage = localization.ActiveLanguageCode;
        var targetLanguage = originalLanguage == "de" ? "en" : "de";
        var notificationOnUiThread = new TaskCompletionSource<bool>();
        model.ContinueCommand.CanExecuteChanged += (_, _) =>
            notificationOnUiThread.TrySetResult(Dispatcher.UIThread.CheckAccess());
        try
        {
            await Task.Run(() => localization.SetLanguage(targetLanguage));
            (await notificationOnUiThread.Task.WaitAsync(TimeSpan.FromSeconds(5))).ShouldBeTrue();
            model.CurrentTitle.ShouldBe(localization.Translate("Home.Learn.FirstSteps"));
        }
        finally
        {
            button.Command = null;
            localization.SetLanguage(originalLanguage);
        }
    }
}
