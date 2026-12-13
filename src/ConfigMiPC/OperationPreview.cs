using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private readonly ScrollViewer workspaceScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly StackPanel previewPanel = new() { Margin = new Thickness(28) };
    private readonly ScrollViewer previewScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
    private bool PreviewVisible => previewScroll.Visibility == Visibility.Visible;
    private void CloseOperationPreview()
    {
        previewScroll.Visibility = Visibility.Collapsed;
        workspaceScroll.Visibility = Visibility.Visible;
        previewPanel.Children.Clear();
        if (renderedIndex >= 0)
            HighlightArea(NavigationLayout.AreaFor(renderedIndex + 1, guardianSection));
    }
    private void HighlightArea(NavigationArea area)
    {
        foreach (var pair in areaButtons)
        {
            pair.Value.Background = Brush(pair.Key == area.Label ? "#E0EAFF" : "#FFFFFF");
            pair.Value.FontWeight = pair.Key == area.Label ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }
    private void ShowOperationPreview(NavigationRoute route)
    {
        var area = NavigationLayout.AreaFor(route.Module, route.Section);
        previewPanel.Children.Clear();
        HighlightArea(area);
        OverviewText(previewPanel, area.Label + " · consulta durante operación", 24);
        OverviewText(previewPanel, "La operación sigue en su pantalla original. Esta vista solo muestra registros existentes; no ejecuta diagnósticos ni cambios.");
        var back = new Button { Content = "Volver a la operación", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 16) };
        back.Click += (_, _) => CloseOperationPreview();
        previewPanel.Children.Add(back);
        try
        {
            var state = GuardianStore.State();
            string date(DateTimeOffset? value) => value?.LocalDateTime.ToString("g") ?? "Sin registro";
            switch (area.Label)
            {
                case "Inicio":
                    OverviewText(previewPanel, "Guardian: " + state.Status + " · " + date(state.Heartbeat));
                    OverviewText(previewPanel, "Última evaluación del espacio: " + state.SpaceLevel);
                    OverviewText(previewPanel, "Avisos registrados: " + state.Alerts.Length + " (sin filtrar)");
                    foreach (var item in OperationJournal.Read().Take(3))
                        OverviewText(previewPanel, item.Label + " · " + item.State);
                    break;
                case "Disco C":
                    var analysis = SystemDiskAnalyzer.Last();
                    OverviewText(previewPanel, analysis is null ? "Sin análisis del disco C" : $"Último análisis {date(analysis.Date)} · " +
                        $"{analysis.Recommendations.Count(r => r.Action == SystemDiskAnalyzer.Move)} elementos para mover · " +
                        $"hasta {analysis.RecoverableBytes / 1073741824d:N1} GB recuperables");
                    break;
                case "Programas":
                    OverviewText(previewPanel, "Último inventario: " + date(state.LastInventory));
                    OverviewText(previewPanel, "Programas observados: " + (state.Apps?.Length.ToString() ?? "Sin inventario"));
                    OverviewText(previewPanel, "Última consulta de actualizaciones: " + date(state.LastUpdateAttempt) + " · " + state.UpdateReviewStatus);
                    foreach (var item in UninstallReview.History().Take(3))
                        OverviewText(previewPanel, item.App.Name + " · " + item.State);
                    break;
                case "Archivos":
                    foreach (var disk in state.Disks.GroupBy(d => d.Root, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderByDescending(d => d.Date).First()).OrderBy(d => d.Root).Take(16))
                        OverviewText(previewPanel, $"{disk.Root} · {disk.FreeBytes / 1073741824d:N1} GiB libres · {date(disk.Date)}");
                    OverviewText(previewPanel, "Última auditoría: " + date(state.LastAudit) + (state.AuditPartial ? " (parcial)" : ""));
                    OverviewText(previewPanel, "Cambios pendientes en último registro: " + state.PendingEvents.Length);
                    break;
                case "Rendimiento":
                    var last = PerformanceReview.History().FirstOrDefault();
                    OverviewText(previewPanel, last is null ? "Sin captura de rendimiento" : $"Captura {date(last.Date)} · CPU {last.Cpu:N1}% · RAM {last.Memory:N1}% · disco {last.Disk:N1}%");
                    if (last is not null)
                        foreach (var finding in last.Findings.Take(5))
                            OverviewText(previewPanel, finding);
                    break;
                case "Gaming":
                    var authorization = GamingSession.Current();
                    OverviewText(previewPanel, authorization is null ? "Sin autorización registrada" : "Última sesión autorizada: " + authorization.Game.Name + " · " + date(authorization.Date) + "; no confirma que siga activa.");
                    OverviewText(previewPanel, GamingTuning.Pending() is null ? "Sin ajustes pendientes registrados" : "Hay ajustes pendientes de restauración.");
                    var reading = GamingReview.History().FirstOrDefault();
                    if (reading is not null)
                        OverviewText(previewPanel, $"Última captura {date(reading.Date)} · CPU {reading.Cpu:N1}% · RAM {reading.Memory:N1}%");
                    break;
                case "Ajustes":
                    var settings = GuardianStore.Settings();
                    OverviewText(previewPanel, "Guardian: " + (settings.Enabled ? "Habilitado" : "Desactivado"));
                    OverviewText(previewPanel, "Unidad preferida registrada: " + (PreferenceStore.Load()?.Root ?? "Sin seleccionar"));
                    OverviewText(previewPanel, "Registros de copias residuales: " + ResidueRecovery.History().Length);
                    break;
            }
        }
        catch (Exception ex) { OverviewText(previewPanel, "Resumen no disponible: " + ex.Message); }
        OverviewText(previewPanel, "Herramientas completas disponibles al terminar la operación.");
        workspaceScroll.Visibility = Visibility.Collapsed;
        previewScroll.Visibility = Visibility.Visible;
        previewScroll.ScrollToTop();
    }
}
