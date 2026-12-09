using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Text.Json;
using JossSteel.Application;

namespace JossSteel.Desktop.ViewModels;

public sealed record SavedRecordMaterialInfo(string Name, string Quantity);

public partial class QuotationsViewModel
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsRecordListOpen))]
    private bool isRecordDetailsOpen;
    public bool IsRecordListOpen => !IsRecordDetailsOpen;

    public string SavedRecordMeasurements
    {
        get
        {
            var draft = SelectedDraftData();
            if (draft?.Panels is { Count: > 0 } panels)
                return string.Join(" · ", panels.Select((p, i) => $"Panel {i + 1}: {DisplayMeasurement(p.Width)} m × {DisplayMeasurement(p.Height)} m"));
            if (draft is not null)
                return $"Width: {(string.IsNullOrWhiteSpace(draft.Width) ? "—" : draft.Width)} m · Height: {(string.IsNullOrWhiteSpace(draft.Height) ? "—" : draft.Height)} m";
            return SelectedRecord?.Estimate is { } estimate
                ? PanelMaterials.Measurements(estimate) : "Measurements unavailable";
        }
    }

    public IReadOnlyList<SavedRecordMaterialInfo> SavedRecordMaterials
    {
        get
        {
            if (SelectedDraftData() is { } draft)
            {
                var rows = new List<SavedRecordMaterialInfo>();
                if (draft.Panels is { Count: > 0 } panels)
                    for (var i = 0; i < panels.Count; i++)
                        rows.AddRange(DraftMaterialInfo(panels[i].Rows, $"Panel {i + 1} · "));
                rows.AddRange(DraftMaterialInfo(draft.Rows, draft.Panels is { Count: > 0 } ? "Shared · " : ""));
                return rows;
            }
            return SelectedRecord?.Estimate is { } estimate ? estimate.Lines.Select(line =>
                new SavedRecordMaterialInfo(PanelMaterials.LineName(estimate, line), $"{line.Quantity:0.###} {line.Unit}")).ToArray() : [];
        }
    }
    public bool HasSavedRecordMaterials => SavedRecordMaterials.Count > 0;

    private static string DisplayMeasurement(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

    private IEnumerable<SavedRecordMaterialInfo> DraftMaterialInfo(IReadOnlyList<DraftMaterialRow> rows, string prefix)
    {
        foreach (var row in rows)
        {
            var material = Workspace.Catalog.AllMaterials.FirstOrDefault(m => m.Id == row.MaterialId);
            var name = row.Code switch { "CURTAIN" => "Slats", "COVER" => "Cover slats", _ => material?.Name ?? row.Code };
            if (prefix.Length > 0 && !row.IsExtra &&
                (row.Code.StartsWith("CENTER-", StringComparison.Ordinal) || row.Code.StartsWith("FOOTBOLT-", StringComparison.Ordinal)) &&
                int.TryParse(row.Code[(row.Code.LastIndexOf('-') + 1)..], out var join))
                name = $"Panels {join}–{join + 1} · {name}";
            var unit = row.Code is "CURTAIN" or "COVER" ? "slats" : material?.Unit ?? "";
            yield return new SavedRecordMaterialInfo(prefix + name, $"{row.Quantity} {unit}".Trim());
        }
    }

    private EstimateDraftData? SelectedDraftData()
    {
        if (SelectedRecord?.Estimate is not { IsDraft: true, DraftJson: { Length: > 0 } json }) return null;
        try { return JsonSerializer.Deserialize<EstimateDraftData>(json); }
        catch (JsonException) { return null; }
    }

    [RelayCommand]
    private void ShowRecordDetails(SavedQuotationRecord? record)
    {
        if (Workspace.Busy || record is null) return;
        var saved = SavedRecords.FirstOrDefault(r => r.Key == record.Key);
        if (saved is null) return;
        SelectedRecord = saved;
        IsRecordDetailsOpen = true;
    }

    [RelayCommand]
    private void BackToRecordList()
    {
        if (!Workspace.Busy) IsRecordDetailsOpen = false;
    }
}
