using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace JossSteel.Desktop.ViewModels;

public partial class EstimatesViewModel
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDetailsStep))]
    private bool isCostsStep;
    public bool IsDetailsStep => !IsCostsStep;

    [RelayCommand]
    private void GoToCosts()
    {
        if (!Workspace.Busy && Projects.HasSelectedProject)
            IsCostsStep = true;
    }

    [RelayCommand]
    private void BackToDetails()
    {
        if (Workspace.Busy) return;
        IsReviewOpen = false;
        IsCostsStep = false;
    }
}
