using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private readonly ProgressBar operationProgress = new() { Height = 8, Minimum = 0, Maximum = 100, Visibility = Visibility.Collapsed, Margin = new Thickness(12, 4, 12, 2) };
    private readonly TextBlock operationTime = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(12, 2, 12, 4) };
    private readonly Button cancelProgress = new() { Content = "Cancelar operación", Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(12, 2, 12, 4) };
    private readonly Stopwatch operationWatch = new();
    private long bytesDone, bytesTotal;
    private double transferSeconds;
    private DispatcherTimer? operationTimer;
    private string operationStage = "";
    private int completed, total;
    // Inicio muestra sus propios pasos: la barra inferior solo deja «Cancelar».
    private bool quietProgress;
    private void StartProgress(string label)
    {
        operationStage = label;
        completed = total = 0;
        bytesDone = bytesTotal = 0;
        transferSeconds = 0;
        operationWatch.Restart();
        cancelProgress.Visibility = diagnostic is null ? Visibility.Collapsed : Visibility.Visible;
        operationProgress.Visibility = operationTime.Visibility = quietProgress ? Visibility.Collapsed : Visibility.Visible;
        operationProgress.IsIndeterminate = true;
        operationTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        operationTimer.Tick -= ProgressTick;
        operationTimer.Tick += ProgressTick;
        operationTimer.Start();
        RefreshProgress();
    }
    private void ProgressTick(object? sender, EventArgs e) => RefreshProgress();
    private void ReportProgress(int done, int count, string stage)
    {
        if (!operationWatch.IsRunning)
            return;
        bytesDone = bytesTotal = 0;
        completed = done;
        total = count;
        operationStage = stage;
        operationProgress.IsIndeterminate = count <= 0;
        if (count > 0)
            operationProgress.Value = Math.Clamp(100d * done / count, 0, 100);
        RefreshProgress();
    }
    private void ReportDownload(long done, long count)
    {
        if (!operationWatch.IsRunning || count <= 0)
            return;
        bytesDone = done;
        bytesTotal = count;
        transferSeconds = operationWatch.Elapsed.TotalSeconds;
        completed = total = 0;
        operationStage = done == count ? "Descarga completa · verificando integridad" : "Descargando actualización";
        operationProgress.IsIndeterminate = done == count;
        operationProgress.Value = Math.Clamp(100d * done / count, 0, 100);
        RefreshProgress();
    }
    private void RefreshProgress()
    {
        var elapsed = operationWatch.Elapsed;
        var count = total > 0 ? $" · {completed}/{total} etapas" : "";
        string estimate = "Sin estimación fiable";
        if (bytesTotal > 0)
        {
            count = $" · {bytesDone / 1048576d:N1}/{bytesTotal / 1048576d:N1} MB ({100d * bytesDone / bytesTotal:N0}%)";
            if (bytesDone >= 1048576 && transferSeconds >= 3 && bytesDone < bytesTotal)
            {
                var remaining = (bytesTotal - bytesDone) * transferSeconds / bytesDone;
                if (remaining >= 0 && remaining <= 36000)
                    estimate = "Restante aprox. de descarga " + TimeSpan.FromSeconds(remaining).ToString(@"hh\:mm\:ss");
            }
        }
        operationTime.Text = $"{operationStage}{count} · {elapsed:hh\\:mm\\:ss} transcurridos · " + estimate;
    }
    private void FinishProgress()
    {
        operationWatch.Stop();
        operationTimer?.Stop();
        operationProgress.IsIndeterminate = false;
        operationProgress.Visibility = cancelProgress.Visibility = Visibility.Collapsed;
        operationTime.Visibility = Visibility.Collapsed;
    }
}
