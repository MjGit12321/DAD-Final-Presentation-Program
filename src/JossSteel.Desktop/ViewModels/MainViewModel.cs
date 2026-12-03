using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JossSteel.Desktop.ViewModels;

public sealed record DatabaseLocation(string Path, bool IsSample);
public sealed record CostRow(string Material, string Quantity, string UnitPrice, string Amount);
public sealed record RevisionRow(string Sequence, string Date, string Before, string After, string Reason);
public sealed record Choice<T>(T Value, string Caption)
{
    public override string ToString() => Caption;
}

public partial class MainViewModel(SteelService service, DatabaseLocation location,
    SampleWorkspace sampleWorkspace) : ObservableObject
{
    public string DatabasePath => location.Path;
    public bool IsSample => location.IsSample;
    public string WorkspaceLabel => IsSample ? "Sample workspace · fictional data" : "Workshop workspace";
    public string ProjectContext => SelectedProject is { Value: var project }
        ? $"{project.Name}  ·  {project.Customer.Name}"
        : "No project selected";
    public string EstimateCount => $"{Estimates.Count} {(Estimates.Count == 1 ? "estimate" : "estimates")}";
    public string QuotationCount => $"{Quotations.Count} {(Quotations.Count == 1 ? "quotation" : "quotations")}";
    public bool HasPreview => PreviewLines.Count > 0;
    public bool HasSavedEstimate => SavedLines.Count > 0;
    public bool HasRevisions => RevisionLines.Count > 0;
    public bool HasQuotation => SelectedQuotation is not null;
    public ObservableCollection<ExtraMaterial> ExtraItems { get; } = [];
    public ObservableCollection<string> ExtraDescriptions { get; } = [];
    private Estimate? reviewedEstimate;
    private (int Id, int Version, decimal Discount, string Reason)? reviewedDiscount;

    [ObservableProperty] private bool ready;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private string status = "Opening database…";
    [ObservableProperty] private int activeTab;
    [ObservableProperty] private string customerName = "";
    [ObservableProperty] private string projectName = "";
    [ObservableProperty] private string projectFilter = "";
    [ObservableProperty] private string height = "";
    [ObservableProperty] private string width = "";
    [ObservableProperty] private string labor = "0";
    [ObservableProperty] private string expenses = "0";
    [ObservableProperty] private string markup = "0";
    [ObservableProperty] private string quantity = "1";
    [ObservableProperty] private string unitPrice = "";
    [ObservableProperty] private string materialCode = "";
    [ObservableProperty] private string materialName = "";
    [ObservableProperty] private string materialUnit = "";
    [ObservableProperty] private string newMaterialPrice = "";
    [ObservableProperty] private string discount = "";
    [ObservableProperty] private string reason = "";
    [ObservableProperty] private string estimateSummary = "";
    [ObservableProperty] private string savedEstimateSummary = "";
    [ObservableProperty] private string quotationOriginal = "";
    [ObservableProperty] private string quotationCurrent = "";
    [ObservableProperty] private string quotationSource = "";
    [ObservableProperty] private string discountPreview = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPreview))] private IReadOnlyList<CostRow> previewLines = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSavedEstimate))] private IReadOnlyList<CostRow> savedLines = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRevisions))] private IReadOnlyList<RevisionRow> revisionLines = [];
    [ObservableProperty] private IReadOnlyList<Choice<Customer>> customers = [];
    [ObservableProperty] private IReadOnlyList<Choice<Project>> projects = [];
    [ObservableProperty] private IReadOnlyList<Choice<Material>> materials = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(EstimateCount))] private IReadOnlyList<Choice<Estimate>> estimates = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(QuotationCount))] private IReadOnlyList<Choice<Quotation>> quotations = [];
    [ObservableProperty] private Choice<Customer>? selectedCustomer;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ProjectContext))] private Choice<Project>? selectedProject;
    [ObservableProperty] private Choice<Material>? selectedMaterial;
    [ObservableProperty] private Choice<Material>? extraMaterial;
    [ObservableProperty] private string? selectedExtra;
    [ObservableProperty] private Choice<Estimate>? selectedEstimate;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasQuotation))] private Choice<Quotation>? selectedQuotation;
    private List<Project> allProjects = [];

    partial void OnSelectedMaterialChanged(Choice<Material>? value) => UnitPrice =
        value?.Value.UnitPriceCents is long cents ? (cents / 100m).ToString("0.00") : "";

    partial void OnProjectFilterChanged(string value) => FilterProjects();

    partial void OnSelectedProjectChanged(Choice<Project>? value)
    {
        ClearProjectRecords();
        InvalidateEstimate();
        ExtraItems.Clear();
        ExtraDescriptions.Clear();
    }

    partial void OnSelectedEstimateChanged(Choice<Estimate>? value)
    {
        SavedEstimateSummary = value is null ? "" : Summary(value.Value);
        SavedLines = value is null ? [] : Lines(value.Value);
    }

    partial void OnSelectedQuotationChanged(Choice<Quotation>? value)
    {
        InvalidateDiscount();
        var quote = value?.Value;
        QuotationOriginal = quote is null ? "" : Money.Format(quote.OriginalCents);
        QuotationCurrent = quote is null ? "" : Money.Format(quote.CurrentCents);
        QuotationSource = quote is null ? "" : $"Estimate #{quote.EstimateId}";
        RevisionLines = quote?.Revisions.Select(r => new RevisionRow($"#{r.Number}",
            DateTime.SpecifyKind(r.CreatedUtc, DateTimeKind.Utc).ToLocalTime().ToString("MMM d, yyyy"),
            Money.Format(r.PreviousCents), Money.Format(r.NewCents), r.Reason)).ToArray() ?? [];
    }

    partial void OnHeightChanged(string value) => InvalidateEstimate();
    partial void OnWidthChanged(string value) => InvalidateEstimate();
    partial void OnLaborChanged(string value) => InvalidateEstimate();
    partial void OnExpensesChanged(string value) => InvalidateEstimate();
    partial void OnMarkupChanged(string value) => InvalidateEstimate();
    partial void OnDiscountChanged(string value) => InvalidateDiscount();
    partial void OnReasonChanged(string value) => InvalidateDiscount();

    [RelayCommand]
    private Task ReloadAsync() => RunAsync(async () =>
    {
        Ready = false;
        var fullPath = Path.GetFullPath(location.Path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await service.InitializeAsync();
        if (IsSample)
            await sampleWorkspace.PopulateAsync();
        await LoadListsAsync();
        if (IsSample && SelectedProject is null)
            SelectedProject = Projects.FirstOrDefault();
        await LoadProjectRecordsAsync();
        Ready = true;
        Status = IsSample ? "Sample workspace ready." : "Database ready.";
    }, requireReady: false);

    [RelayCommand]
    private Task AddCustomerAsync() => RunAsync(async () =>
    {
        var id = await service.AddCustomerAsync(CustomerName);
        CustomerName = "";
        await LoadListsAsync(customerId: id);
        Status = "Customer saved.";
    });

    [RelayCommand]
    private Task AddProjectAsync() => RunAsync(async () =>
    {
        var id = await service.AddProjectAsync(
            SelectedCustomer?.Value.Id ?? throw new BusinessRuleException("Select a customer."), ProjectName);
        ProjectName = "";
        ProjectFilter = "";
        await LoadListsAsync(projectId: id);
        await LoadProjectRecordsAsync();
        Status = "Project saved and selected.";
    });

    [RelayCommand]
    private Task OpenProjectAsync() => RunAsync(async () =>
    {
        ProjectId();
        await LoadProjectRecordsAsync();
        Status = $"Opened {SelectedProject!.Caption}.";
    });

    [RelayCommand]
    private Task SavePriceAsync() => RunAsync(async () =>
    {
        var material = SelectedMaterial?.Value ?? throw new BusinessRuleException("Select a catalog material.");
        await service.SetPriceAsync(material.Id, Number(UnitPrice, "Unit price"));
        await LoadListsAsync(materialId: material.Id);
        InvalidateEstimate();
        Status = "Unit price saved for future estimates.";
    });

    [RelayCommand]
    private Task AddMaterialAsync() => RunAsync(async () =>
    {
        var id = await service.AddMaterialAsync(MaterialCode, MaterialName, MaterialUnit,
            Number(NewMaterialPrice, "Unit price"));
        MaterialCode = MaterialName = MaterialUnit = NewMaterialPrice = "";
        await LoadListsAsync(materialId: id);
        Status = "Material added.";
    });

    [RelayCommand]
    private Task AddExtraAsync() => RunAsync(() =>
    {
        var material = ExtraMaterial?.Value ?? throw new BusinessRuleException("Select an extra material.");
        var quantity = Number(Quantity, "Quantity");
        if (quantity is <= 0 or > 10_000 || decimal.Round(quantity, 3) != quantity)
            throw new BusinessRuleException("Enter a quantity from 0.001 to 10,000 with at most three decimal places.");
        ExtraItems.Add(new ExtraMaterial(material.Id, quantity));
        ExtraDescriptions.Add($"{ExtraItems.Count}. {material.Name} — {quantity:0.###} {material.Unit}");
        InvalidateEstimate();
        Status = "Extra material added to the draft.";
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task RemoveExtraAsync() => RunAsync(() =>
    {
        var index = SelectedExtra is null ? -1 : ExtraDescriptions.IndexOf(SelectedExtra);
        if (index < 0)
            throw new BusinessRuleException("Select an extra to remove.");
        ExtraItems.RemoveAt(index);
        ExtraDescriptions.RemoveAt(index);
        for (var i = index; i < ExtraDescriptions.Count; i++)
            ExtraDescriptions[i] = $"{i + 1}{ExtraDescriptions[i][ExtraDescriptions[i].IndexOf('.')..]}";
        InvalidateEstimate();
        Status = "Extra material removed.";
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task PreviewEstimateAsync() => RunAsync(async () =>
    {
        InvalidateEstimate();
        reviewedEstimate = await service.PreviewEstimateAsync(Input());
        EstimateSummary = Summary(reviewedEstimate);
        PreviewLines = Lines(reviewedEstimate);
        Status = "Review the estimate before saving.";
    });

    [RelayCommand]
    private Task SaveEstimateAsync() => RunAsync(async () =>
    {
        var preview = reviewedEstimate ?? throw new BusinessRuleException("Preview the estimate before saving.");
        var saved = await service.SaveEstimateAsync(Input(), preview);
        InvalidateEstimate();
        await LoadProjectRecordsAsync(saved.Id);
        Status = $"Estimate #{saved.Id} saved.";
    });

    [RelayCommand]
    private Task CreateQuotationAsync() => RunAsync(async () =>
    {
        var estimate = SelectedEstimate?.Value ?? throw new BusinessRuleException("Select a saved estimate.");
        var quote = await service.CreateQuotationAsync(ProjectId(), estimate.Id);
        await LoadProjectRecordsAsync(estimate.Id, quote.Id);
        Status = $"Quotation #{quote.Id} saved.";
    });

    [RelayCommand]
    private Task PreviewDiscountAsync() => RunAsync(() =>
    {
        var quote = SelectedQuotation?.Value ?? throw new BusinessRuleException("Select a quotation.");
        var amount = Number(Discount, "Discount");
        var newTotal = service.PreviewDiscount(quote, amount, Reason);
        reviewedDiscount = (quote.Id, quote.RevisionNumber, amount, Reason);
        DiscountPreview = $"Current {Money.Format(quote.CurrentCents)} → Revised {Money.Format(newTotal)}";
        Status = "Review the revised total before saving.";
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task SaveDiscountAsync() => RunAsync(async () =>
    {
        var preview = reviewedDiscount ?? throw new BusinessRuleException("Preview the discount before saving.");
        InvalidateDiscount();
        await service.ReviseQuotationAsync(preview.Id, preview.Version, preview.Discount, preview.Reason);
        Discount = Reason = "";
        await LoadProjectRecordsAsync(SelectedEstimate?.Value.Id, preview.Id);
        Status = "Discount revision committed.";
    });

    private async Task LoadListsAsync(int? customerId = null, int? projectId = null, int? materialId = null)
    {
        customerId ??= SelectedCustomer?.Value.Id;
        projectId ??= SelectedProject?.Value.Id;
        materialId ??= SelectedMaterial?.Value.Id;
        var extraId = ExtraMaterial?.Value.Id;
        Customers = (await service.CustomersAsync()).Select(c => new Choice<Customer>(c, $"{c.Name} (#{c.Id})")).ToArray();
        SelectedCustomer = Customers.FirstOrDefault(c => c.Value.Id == customerId);
        allProjects = await service.ProjectsAsync();
        FilterProjects(projectId);
        Materials = (await service.MaterialsAsync()).Select(m => new Choice<Material>(m,
            $"{m.Name} ({m.Unit}) • {(m.UnitPriceCents is long cents ? Money.Format(cents) : "price needed")}")).ToArray();
        SelectedMaterial = Materials.FirstOrDefault(m => m.Value.Id == materialId);
        ExtraMaterial = Materials.FirstOrDefault(m => m.Value.Id == extraId);
    }

    private void FilterProjects(int? projectId = null)
    {
        var previous = SelectedProject;
        projectId ??= previous?.Value.Id;
        var choices = allProjects.Select(p => new Choice<Project>(p, $"{p.Name} — {p.Customer.Name} (#{p.Id})"))
            .Where(p => p.Caption.Contains(ProjectFilter.Trim(), StringComparison.CurrentCultureIgnoreCase));
        Projects = choices.Select(p => p.Value.Id == previous?.Value.Id ? previous : p).ToArray();
        SelectedProject = Projects.FirstOrDefault(p => p.Value.Id == projectId);
    }

    private async Task LoadProjectRecordsAsync(int? estimateId = null, int? quotationId = null)
    {
        if (SelectedProject is null)
        {
            ClearProjectRecords();
            return;
        }
        var projectId = ProjectId();
        Estimates = (await service.EstimatesAsync(projectId)).Select(e => new Choice<Estimate>(e,
            $"Estimate #{e.Id} • {e.HeightMetres:0.###} × {e.WidthMetres:0.###} m • {Money.Format(e.TotalCents)}")).ToArray();
        SelectedEstimate = Estimates.FirstOrDefault(e => e.Value.Id == estimateId) ?? Estimates.FirstOrDefault();
        Quotations = (await service.QuotationsAsync(projectId)).Select(q => new Choice<Quotation>(q,
            $"Quotation #{q.Id} • {Money.Format(q.CurrentCents)}")).ToArray();
        SelectedQuotation = Quotations.FirstOrDefault(q => q.Value.Id == quotationId) ?? Quotations.FirstOrDefault();
    }

    private void ClearProjectRecords()
    {
        Estimates = [];
        Quotations = [];
        SelectedEstimate = null;
        SelectedQuotation = null;
    }

    private void InvalidateEstimate()
    {
        reviewedEstimate = null;
        EstimateSummary = "";
        PreviewLines = [];
    }

    private void InvalidateDiscount()
    {
        reviewedDiscount = null;
        DiscountPreview = "";
    }

    private int ProjectId() => SelectedProject?.Value.Id ??
        throw new BusinessRuleException("Select a project in the Projects tab.");

    private EstimateInput Input() => new(ProjectId(), Number(Height, "Height"), Number(Width, "Width"),
        Number(Labor, "Labor"), Number(Expenses, "Other expenses"), Number(Markup, "Markup"), ExtraItems.ToArray());

    private static decimal Number(string value, string label) =>
        decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.CurrentCulture, out var number)
            ? number : throw new BusinessRuleException($"Enter a valid number for {label.ToLowerInvariant()}.");

    private static string Summary(Estimate e) =>
        $"Materials {Money.Format(e.Lines.Sum(l => l.TotalCents))}  •  Labor {Money.Format(e.LaborCents)}  •  " +
        $"Expenses {Money.Format(e.ExpensesCents)}  •  Markup {Money.Format(e.MarkupCents)}  •  Total {Money.Format(e.TotalCents)}";

    private static CostRow[] Lines(Estimate e) => e.Lines.Select(l => new CostRow(
        $"{l.Name}{(l.IsExtra ? " (extra)" : "")}", $"{l.Quantity:0.###} {l.Unit}",
        Money.Format(l.UnitPriceCents), Money.Format(l.TotalCents))).ToArray();

    private async Task RunAsync(Func<Task> work, bool requireReady = true)
    {
        if (Busy || (requireReady && !Ready))
            return;
        Busy = true;
        try
        {
            await work();
        }
        catch (BusinessRuleException ex)
        {
            Status = ex.Message;
        }
        catch (DbUpdateConcurrencyException)
        {
            Status = "Another operation changed the record. Reopen the project and preview again.";
        }
        catch (Exception ex) when (ex is SqliteException or DbUpdateException or IOException or UnauthorizedAccessException)
        {
            Status = Ready ? "Database operation failed. Reopen the project to check the saved records."
                : "Cannot open the database. Check its path and write permissions, then retry.";
        }
        catch (Exception ex) when (!Ready && ex is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            Status = "Cannot initialize the database. Check its path and configuration, then retry.";
        }
        finally
        {
            Busy = false;
        }
    }
}
