using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP_Core.Preferences;
using Moq;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Onboarding.LearningPath;
using Shouldly;
using Xunit;

namespace UnitTests.Onboarding;

/// <summary>Language changes must notify bound commands on the UI thread.</summary>
[Collection("LocalizationSingleton")]
public sealed class LearningPathLocalizationTests
{
    [AvaloniaFact]
    public async Task BackgroundLanguageChange_RefreshesBoundCommandsOnUiThread()
    {
        var preferences = new Mock<ILearningPreferences>();
        preferences.Setup(p => p.GetCompletedLearningChapters()).Returns(Array.Empty<int>());
        preferences.Setup(p => p.GetLastLearningChapter()).Returns(1);
        var localization = LocalizationService.Instance;
        var originalLanguage = localization.ActiveLanguageCode;
        var model = new LearningPathViewModel(preferences.Object);
        var button = new Button { Command = model.ContinueCommand };
        var notifications = new List<bool>();
        model.ContinueCommand.CanExecuteChanged += OnCanExecuteChanged;
        try
        {
            await Task.Run(() => localization.SetLanguage(originalLanguage == "de" ? "en" : "de"));
            Dispatcher.UIThread.RunJobs();
            notifications.ShouldNotBeEmpty();
            notifications.ShouldAllBe(onUiThread => onUiThread);
            model.CurrentTitle.ShouldBe(localization.Translate("Home.Learn.FirstSteps"));
        }
        finally
        {
            button.Command = null;
            model.ContinueCommand.CanExecuteChanged -= OnCanExecuteChanged;
            localization.SetLanguage(originalLanguage);
        }

        void OnCanExecuteChanged(object? sender, EventArgs args) =>
            notifications.Add(Dispatcher.UIThread.CheckAccess());
    }
}
