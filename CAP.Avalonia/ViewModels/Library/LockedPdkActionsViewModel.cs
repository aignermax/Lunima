using CAP.Avalonia.ViewModels.Dies;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Library;

/// <summary>Contextual routes from a locked PDK into a compatible chiplet or design.</summary>
public partial class LockedPdkActionsViewModel : ObservableObject
{
    private readonly Func<string, Task> _newDesign;

    /// <summary>Creates actions using the existing creation workflows.</summary>
    public LockedPdkActionsViewModel(PdkInfoViewModel pdk, NewDieViewModel newDie, Func<string, Task> newDesign)
    {
        Pdk = pdk;
        NewDie = newDie;
        _newDesign = newDesign;
    }

    /// <summary>The selected library row.</summary>
    public PdkInfoViewModel Pdk { get; }

    /// <summary>Existing undoable chiplet creation flow.</summary>
    public NewDieViewModel NewDie { get; }

    [ObservableProperty] private bool _isAddingChiplet;

    /// <summary>Requests dismissal after navigation.</summary>
    public Action? CloseRequested { get; set; }

    [RelayCommand]
    private void AddChiplet()
    {
        NewDie.Prepare(Pdk.Name);
        IsAddingChiplet = NewDie.SelectedProcess != null;
    }

    [RelayCommand]
    private async Task NewDesign()
    {
        CloseRequested?.Invoke();
        await _newDesign(Pdk.Name);
    }
}
