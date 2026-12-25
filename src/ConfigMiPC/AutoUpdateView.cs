using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private readonly Button updateNotice = new() { Content = "Buscar actualización", Visibility = Visibility.Visible, Padding = new Thickness(12, 5, 12, 5), ToolTip = "Buscar actualizaciones de ConfigMiPC en GitHub." };
    private DispatcherTimer? updateTimer;
    private bool checkingUpdate;
    private void ConfigureUpdates()
    {
        updateNotice.Click += async (_, _) =>
        {
            try
            {
                await CheckForUpdate(manual: true);
            }
            catch (Exception ex) { status.Text = "Actualización no completada: " + ex.Message; }
        };
        Loaded += async (_, _) =>
        {
            updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
            updateTimer.Tick += async (_, _) => await CheckForUpdate();
            updateTimer.Start();
            await CheckForUpdate();
        };
        Closed += (_, _) => updateTimer?.Stop();
    }
    private async Task CheckForUpdate(bool manual = false)
    {
        if (checkingUpdate || !manual && (diagnostic is not null || externalOperation || GamingSession.KnownGameOrRecordingRunning()))
        {
            if (manual)
                status.Text = checkingUpdate ? "Ya se está comprobando si hay actualizaciones." : "La comprobación está aplazada mientras hay una operación, un juego o una grabación en curso.";
            return;
        }
        checkingUpdate = true;
        updateNotice.ToolTip = "Buscando actualizaciones en GitHub…";
        if (manual)
            status.Text = "Buscando actualizaciones en GitHub…";
        ReleaseCheck? release;
        try
        {
            release = await UpdateService.Check(CancellationToken.None);
            ShowUpdateStatus(release);
        }
        catch (Exception ex)
        {
            ShowUpdateFailure();
            if (manual)
                status.Text = "No se pudo comprobar GitHub: " + ex.Message;
            return;
        }
        finally { checkingUpdate = false; }
        if (!manual)
            return;
        if (release is { Different: true })
        {
            status.Text = "Hay una actualización disponible.";
            if (OperationActive || GamingSession.KnownGameOrRecordingRunning())
            {
                status.Text = "Actualización disponible; termina la operación, juego o grabación para instalarla.";
                return;
            }
            await InstallUpdate(release);
        }
        else
            status.Text = release is null ? "La compilación más reciente todavía no tiene un paquete publicado." : "ConfigMiPC está al día.";
    }
    private void ShowUpdateStatus(ReleaseCheck? release)
    {
        updateNotice.Content = release is { Different: true } ? "Actualización disponible" : "Buscar actualización";
        var result = release is null ? "Publicación pendiente." : release.Different ? "Actualización disponible." : "ConfigMiPC está al día.";
        updateNotice.ToolTip = result + " Pulsa para buscar en GitHub.";
    }
    private void ShowUpdateFailure()
    {
        updateNotice.Content = "Buscar actualización";
        updateNotice.ToolTip = "No se pudo comprobar GitHub. Pulsa para volver a buscar.";
    }
    private async Task InstallUpdate(ReleaseCheck release)
    {
        if (ConfigMiPC.Core.BuildChannel.IsDevelopment)
        {
            status.Text = ConfigMiPC.Core.BuildChannel.UpdateMessage;
            return;
        }
        if (diagnostic is not null || externalOperation)
        {
            status.Text = "Termina la operación actual antes de actualizar.";
            return;
        }
        if (continuous.IsRunning)
        {
            status.Text = "Finaliza la monitorización en Detalles del computador antes de instalar la actualización.";
            NavigateRoute(new ConfigMiPC.Core.NavigationRoute("Detalles del computador", 1, "monitor"));
            return;
        }
        if (GamingTuning.Pending() is not null)
        {
            status.Text = "Restaura los ajustes Gaming antes de actualizar.";
            NavigateRoute(new ConfigMiPC.Core.NavigationRoute("Sesión y requisitos", 5, "gaming"));
            return;
        }
        if (GuardianStore.Settings().Enabled)
        {
            status.Text = "Desactiva Guardian antes de actualizar.";
            NavigateRoute(new ConfigMiPC.Core.NavigationRoute("Guardian", 5));
            return;
        }
        if (System.Windows.MessageBox.Show(this, "¿Descargar y actualizar ConfigMiPC?\n" + release.Notes + "\nSe verificará la integridad, se conservará el ejecutable anterior y se cerrará la aplicación para reiniciarla. No se modifican tus datos.", "Actualización disponible", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        bool launched = false;
        await RunDiagnostic("Preparando actualización...", async token =>
        {
            if (await UpdateActivityGate.Reason(token) is string reason)
            {
                status.Text = "Actualización aplazada: " + reason;
                return;
            }
            if (GuardianStore.Settings().Enabled || GamingTuning.Pending() is not null)
                throw new InvalidOperationException("Desactiva Guardian y restaura Gaming antes de actualizar.");
            var progress = new Progress<(long Done, long Total)>(p => { if (!token.IsCancellationRequested) ReportDownload(p.Done, p.Total); });
            var stages = new Progress<string>(stage => { if (!token.IsCancellationRequested) ReportProgress(0, 0, stage); });
            var candidate = await PortableUpdater.Prepare(release, progress, token, stages);
            token.ThrowIfCancellationRequested();
            if (await UpdateActivityGate.Reason(token) is string later)
            {
                status.Text = "Actualización aplazada: " + later;
                return;
            }
            if (GuardianStore.Settings().Enabled || GamingTuning.Pending() is not null)
                throw new InvalidOperationException("Guardian o Gaming requieren revisión antes de actualizar.");
            token.ThrowIfCancellationRequested();
            status.Text = "Preparando reinicio para actualizar.";
            // Keep the foreground reservation and operation lease through helper launch.
            PortableUpdater.StartHelper(candidate);
            launched = true;
        }, deferDuringGaming: true);
        if (launched)
            System.Windows.Application.Current.Shutdown();
    }
}
