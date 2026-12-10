using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Threading;
using System.ComponentModel;
using Avalonia.Input;
using Avalonia;
using Avalonia.Media;
using Avalonia.VisualTree;
using JossSteel.Desktop.ViewModels;
using JossSteel.Domain;

namespace JossSteel.Desktop.Views;

public partial class EstimatesView : UserControl
{
    private EstimatesViewModel? stepModel;
    private bool bomDialogOpen;
    private bool saveDialogOpen;
    private bool? reviewColumnsWide;
    private readonly TranslateTransform reviewSummaryPosition = new();

    public EstimatesView()
    {
        InitializeComponent();
        ReviewCostSummary.RenderTransform = reviewSummaryPosition;
        AddHandler(InputElement.PointerPressedEvent, EditBomQuantity, RoutingStrategies.Tunnel);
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
        else if (args.PropertyName == nameof(EstimatesViewModel.IsReviewOpen) && stepModel?.IsReviewOpen == true)
            Dispatcher.UIThread.Post(() => ReviewScroll.Offset = default);
    }

    private void ArrangeReviewColumns(object? sender, SizeChangedEventArgs args)
    {
        var wide = args.NewSize.Width >= 1180;
        if (reviewColumnsWide != wide)
        {
            reviewColumnsWide = wide;
            ReviewColumns.ColumnDefinitions = new ColumnDefinitions(wide ? "*,24,360" : "*");
            ReviewColumns.RowDefinitions = new RowDefinitions(wide ? "Auto" : "Auto,20,Auto");
            Grid.SetColumn(ReviewCostSummary, wide ? 2 : 0);
            Grid.SetRow(ReviewCostSummary, wide ? 0 : 2);
        }
        Dispatcher.UIThread.Post(UpdateReviewSummaryPosition);
    }

    private void OnReviewScrolled(object? sender, ScrollChangedEventArgs args) => UpdateReviewSummaryPosition();

    private void OnReviewSummarySizeChanged(object? sender, SizeChangedEventArgs args) => UpdateReviewSummaryPosition();

    private void UpdateReviewSummaryPosition()
    {
        const double topGap = 12;
        var summaryHeight = ReviewCostSummary.Bounds.Height;
        var start = ReviewColumns.TranslatePoint(default, ReviewScroll);
        if (reviewColumnsWide != true || summaryHeight <= 0 ||
            summaryHeight + topGap > ReviewScroll.Viewport.Height || start is null)
        {
            // A stacked or taller-than-viewport summary must remain fully reachable.
            reviewSummaryPosition.Y = 0;
            return;
        }
        var availableTravel = Math.Max(0, ReviewColumns.Bounds.Height - summaryHeight);
        reviewSummaryPosition.Y = Math.Clamp(topGap - start.Value.Y, 0, availableTravel);
    }

    private async void EditBomQuantity(object? sender, PointerPressedEventArgs args)
    {
        var input = args.Source as TextBox ?? (args.Source as Visual)?.GetVisualAncestors().OfType<TextBox>().FirstOrDefault();
        if (input is { DataContext: TakeoffRow row } && !row.IsQuantityReadOnly &&
            args.GetCurrentPoint(input).Properties.IsLeftButtonPressed)
        {
            args.Handled = true;
            await ConfirmBomChangeAsync(row, edit: true);
        }
    }

    private async void EditBomQuantityKey(object? sender, KeyEventArgs args)
    {
        if ((args.Key is Key.Enter or Key.F2) && sender is TextBox { DataContext: TakeoffRow row } && !row.IsQuantityReadOnly)
        {
            args.Handled = true;
            await ConfirmBomChangeAsync(row, edit: true);
        }
    }

    private async void ConfirmSaveDraft(object? sender, RoutedEventArgs args) => await ConfirmSaveAsync(draft: true);
    private async void ConfirmFinalizeQuotation(object? sender, RoutedEventArgs args) => await ConfirmSaveAsync(draft: false);

    private async Task ConfirmSaveAsync(bool draft)
    {
        if (saveDialogOpen || bomDialogOpen || DataContext is not EstimatesViewModel model ||
            model.Projects.Workspace.Busy || !model.Projects.HasSelectedProject || (!draft && !model.CanFinalize) ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;
        var projectId = model.Projects.SelectedProject!.Value.Id;
        saveDialogOpen = true;
        try
        {
            var dialog = new QuotationSaveDialog(model, draft);
            if (!await dialog.ShowDialog<bool>(owner) || DataContext != model || model.Projects.Workspace.Busy ||
                model.Projects.SelectedProject?.Value.Id != projectId || (!draft && !model.CanFinalize))
                return;
            if (draft) await model.SaveDraftCommand.ExecuteAsync(null);
            else await model.FinalizeQuotationCommand.ExecuteAsync(null);
        }
        finally { saveDialogOpen = false; }
    }

    private async void RemoveBomMaterial(object? sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: TakeoffRow row })
            await ConfirmBomChangeAsync(row, edit: false);
    }

    private async Task ConfirmBomChangeAsync(TakeoffRow row, bool edit)
    {
        var model = row.Draft;
        if (bomDialogOpen || DataContext is not EstimatesViewModel root || !root.OwnsPanelDraft(model) || model.Projects.Workspace.Busy ||
            !model.TakeoffRows.Contains(row) || TopLevel.GetTopLevel(this) is not Window owner)
            return;
        bomDialogOpen = true;
        row.PendingQuantity = row.Quantity;
        row.PendingCutLength = row.ExtraCutLengthMetres?.ToString("0.###") ?? "";
        try
        {
            var dialog = new BomChangeDialog(row, edit);
            if (!await dialog.ShowDialog<bool>(owner) || DataContext != root || !root.OwnsPanelDraft(model) ||
                model.Projects.Workspace.Busy || !model.TakeoffRows.Contains(row))
                return;
            if (edit)
            {
                await model.ApplyBomEditAsync(row);
            }
            else
                await model.RemoveMaterialCommand.ExecuteAsync(row);
        }
        finally
        {
            row.PendingQuantity = row.Quantity;
            row.PendingCutLength = row.ExtraCutLengthMetres?.ToString("0.###") ?? "";
            bomDialogOpen = false;
        }
    }

    private async void OpenExtraDialog(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not EstimatesViewModel root || sender is not Control { DataContext: EstimatesViewModel model } ||
            !root.OwnsPanelDraft(model) || model.Projects.Workspace.Busy || !model.Projects.HasSelectedProject ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;
        model.ResetExtraMaterialPicker();
        var form = ((IDataTemplate)Resources["AddExtraForm"]!).Build(model)!;
        var dialog = new AddFormDialog("Add material to quotation", form, model, model.Projects.Workspace, model.AddExtraCommand, "Add material")
        {
            Width = 560,
            Height = double.NaN,
            MinHeight = 0,
            MaxHeight = Math.Max(320, owner.ClientSize.Height - 64),
            SizeToContent = SizeToContent.Height,
            CanResize = false
        };
        void Added(object? source, EventArgs e) => dialog.Complete();
        model.ExtraAdded += Added;
        try { await dialog.ShowDialog(owner); }
        finally { model.ExtraAdded -= Added; model.ResetExtraMaterialPicker(); }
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
