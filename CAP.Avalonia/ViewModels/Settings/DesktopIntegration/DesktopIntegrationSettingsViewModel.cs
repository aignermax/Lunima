using System.Globalization;
using CAP.Avalonia.Services.DesktopIntegration.Registration;
using CAP.Avalonia.Services.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Settings.DesktopIntegration;

/// <summary>
/// Shows which Lunima opens <c>lunima://</c> links ("Open in Lunima Desktop" in the web app) and
/// <c>.lun</c> files, and lets the user make this copy the one.
/// </summary>
public partial class DesktopIntegrationSettingsViewModel : ObservableObject
{
    private readonly IShellRegistration _registration;

    /// <summary>What opens links and files now.</summary>
    [ObservableProperty]
    private string _statusText = string.Empty;

    /// <summary>The other program that opens links and files; empty unless another copy does.</summary>
    [ObservableProperty]
    private string _otherHandler = string.Empty;

    /// <summary>Why the last registration was incomplete; empty when it was not.</summary>
    [ObservableProperty]
    private string _problemText = string.Empty;

    /// <summary>Whether this copy opens links and files.</summary>
    [ObservableProperty]
    private bool _isThisCopy;

    /// <summary>Whether this copy can (re)register itself.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RegisterCommand))]
    private bool _canRegister;

    /// <summary>Whether a query or registration is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RegisterCommand))]
    private bool _isBusy;

    /// <summary>Creates the page state and reads the current registration.</summary>
    public DesktopIntegrationSettingsViewModel(IShellRegistration registration)
    {
        _registration = registration;
        RefreshCommand.Execute(null);
    }

    /// <summary>Reads the current registration again.</summary>
    [RelayCommand]
    private Task RefreshAsync() => RunAsync(_registration.QueryAsync);

    /// <summary>Makes this copy open links and files, even when another copy did.</summary>
    [RelayCommand(CanExecute = nameof(CanRegisterNow))]
    private Task RegisterAsync() => RunAsync(_registration.RegisterAsync);

    private bool CanRegisterNow() => CanRegister && !IsBusy;

    private async Task RunAsync(Func<CancellationToken, Task<ShellRegistrationStatus>> step)
    {
        IsBusy = true;
        try
        {
            Apply(await Task.Run(() => step(CancellationToken.None)));
        }
        catch (Exception ex)
        {
            // The page must stay usable whatever the registry or file system throws; say what failed.
            ProblemText = string.Format(CultureInfo.CurrentCulture,
                LocalizationService.Instance.Translate("DesktopIntegration.Problem"), ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Apply(ShellRegistrationStatus status)
    {
        var localization = LocalizationService.Instance;
        StatusText = localization.Translate($"DesktopIntegration.State.{status.State}");
        OtherHandler = status.State == ShellRegistrationState.OtherCopy ? status.Handler ?? string.Empty : string.Empty;
        ProblemText = status.Problem == null
            ? string.Empty
            : string.Format(CultureInfo.CurrentCulture, localization.Translate("DesktopIntegration.Problem"), status.Problem);
        IsThisCopy = status.State == ShellRegistrationState.ThisCopy;
        CanRegister = status.State is ShellRegistrationState.OtherCopy or ShellRegistrationState.NotRegistered
            || (IsThisCopy && status.Problem != null);
    }
}
