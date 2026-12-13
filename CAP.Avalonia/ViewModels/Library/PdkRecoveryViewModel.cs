using System.Globalization;
using CAP.Avalonia.Services.Localization;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Library;

/// <summary>Contextual diagnosis and explicit editor entry for a hidden component.</summary>
public partial class PdkRecoveryViewModel : ObservableObject
{
    private readonly PdkComponentRecovery _recovery;
    private readonly Func<Task> _open;

    /// <summary>Creates a read-only diagnosis with an explicit recovery action.</summary>
    public PdkRecoveryViewModel(PdkComponentRecovery recovery, Func<Task> open)
    {
        _recovery = recovery;
        _open = open;
        LocalizationWeakSubscription.Subscribe(this, static (self, _) => self.OnPropertyChanged(nameof(Reason)));
    }

    /// <summary>The hidden component's original name.</summary>
    public string ComponentName => _recovery.Component.Name;

    /// <summary>Exact validation coordinates and bounds, with units in every language.</summary>
    public string Reason => string.Join("\n", _recovery.Failures.Select(f => string.Format(
        CultureInfo.InvariantCulture, LocalizationService.Instance.Translate("PdkRecovery.Bounds"),
        f.Pin, f.Axis, f.Position, f.Limit)));

    [RelayCommand]
    private Task OpenEditor() => _open();
}
