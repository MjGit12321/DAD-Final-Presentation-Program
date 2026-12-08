using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Threading;
using System.ComponentModel;
using JossSteel.Desktop.ViewModels;
using JossSteel.Domain;

namespace JossSteel.Desktop.Views;

public partial class EstimatesView : UserControl
{
    private EstimatesViewModel? stepModel;

    public EstimatesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (stepModel is not null) stepModel.PropertyChanged -= OnStepChanged;
            stepModel = DataContext as EstimatesViewModel;
            if (stepModel is not null) stepModel.PropertyChanged += OnStepChanged;
        };
    }

    private void OnStepChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(EstimatesViewModel.IsCostsStep))
            Dispatcher.UIThread.Post(() => QuotationScroll.Offset = default);
    }

    private async void OpenExtraDialog(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not EstimatesViewModel model || model.Projects.Workspace.Busy || !model.Projects.HasSelectedProject ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;
        model.ExtraMaterial = null;
        model.Quantity = "1";
        var form = ((IDataTemplate)Resources["AddExtraForm"]!).Build(model)!;
        var dialog = new AddFormDialog("Add material to quotation", form, model, model.Projects.Workspace, model.AddExtraCommand, "Add");
        void Added(object? source, EventArgs e) => dialog.Complete();
        model.ExtraAdded += Added;
        try { await dialog.ShowDialog(owner); }
        finally { model.ExtraAdded -= Added; model.ExtraMaterial = null; model.Quantity = "1"; }
    }

    private async void SelectQuotationProject(object? sender, SelectionChangedEventArgs args)
    {
        // Let the two-way selection binding finish before reading the selected project.
        await Task.Yield();
        if (DataContext is EstimatesViewModel model && !model.Projects.IsRefreshing &&
            sender is ComboBox { SelectedItem: Choice<Project> selected } &&
            model.Projects.SelectedProject?.Value.Id == selected.Value.Id)
            await model.LoadProjectCommand.ExecuteAsync(null);
    }
}
