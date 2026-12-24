using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using RistoManager.Application.Management;

namespace RistoManager.UI.ViewModels;

public partial class ReportsViewModel(ReportService service, ILogger<ReportsViewModel> logger) : PeriodViewModel(logger)
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rises), nameof(MaxMonthly), nameof(MaxCategory))]
    private CostReport? _report;

    public string Rises => Report is { ComparableCount: > 0 } r ? $"{r.RiseCount} su {r.ComparableCount}" : "—";
    public decimal MaxMonthly => Report?.Months.Select(m => m.Total).DefaultIfEmpty(1m).Max() ?? 1m;
    public decimal MaxCategory => Report?.Categories.Select(c => c.Total).DefaultIfEmpty(1m).Max() ?? 1m;

    protected override async Task RefreshAsync(DateOnly from, DateOnly to)
    {
        Report = await service.LoadAsync(from, to);
        Status = $"Periodo visualizzato e pronto per l’esportazione   {from:dd/MM/yyyy} – {to:dd/MM/yyyy}   ·   " +
            (Report.Months.Count == 0 ? "Nessun movimento registrato." :
            $"{Report.PurchaseCount} acquisti e {Report.Expenses.Count} spese.");
    }

    public Task ExportAsync(string path) => RunAsync(async () =>
    {
        if (Report is not { } report || report.From != ParseDate(From) || report.To != ParseDate(To))
            throw new InvalidOperationException("Aggiornare il periodo prima di esportare.");
        await service.ExportAsync(report, path);
        Status = $"Report esportato dal {report.From:dd/MM/yyyy} al {report.To:dd/MM/yyyy} in {path}";
    });
}
