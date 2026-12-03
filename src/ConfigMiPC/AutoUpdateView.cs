using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ConfigMiPC.Modules;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private readonly Button updateNotice=new(){Content="Actualización: sin comprobar",Visibility=Visibility.Visible,Padding=new Thickness(10,6,10,6),Margin=new Thickness(3)};
    private DispatcherTimer? updateTimer;
    private ReleaseCheck? availableUpdate;
    private bool checkingUpdate;
    private void ConfigureUpdates()
    {
        updateNotice.Click+=async(_,_)=>{try{if(availableUpdate is not null)await InstallUpdate(availableUpdate);else NavigateRoute(new ConfigMiPC.Core.NavigationRoute("Actualización de ConfigMiPC",23));}catch(Exception ex){status.Text="Actualización no completada: "+ex.Message;}};
        Loaded+=async(_,_)=>{
            updateTimer=new DispatcherTimer{Interval=TimeSpan.FromHours(6)};
            updateTimer.Tick+=async(_,_)=>await CheckUpdateInBackground();
            updateTimer.Start();await CheckUpdateInBackground();
        };
        Closed+=(_,_)=>updateTimer?.Stop();
    }
    private async Task CheckUpdateInBackground()
    {
        if(checkingUpdate||diagnostic is not null||externalOperation||GamingSession.KnownGameOrRecordingRunning())return;
        checkingUpdate=true;updateNotice.Content="Comprobando versión…";
        try
        {
            var release=await UpdateService.Check(CancellationToken.None);
            ShowUpdateStatus(release);
        }
        catch{ShowUpdateFailure();}
        finally{checkingUpdate=false;}
    }
    private void ShowUpdateStatus(ReleaseCheck? release)
    {
        availableUpdate=release is {Different:true}?release:null;
        updateNotice.Content=release is null?"Actualización: publicación pendiente":release.Different?"Actualizar ConfigMiPC":"ConfigMiPC al día";
        updateNotice.ToolTip="Comprobación: "+DateTimeOffset.Now.ToLocalTime().ToString("g")+" · "+(release?.Tag??"Sin paquete confirmado para main")+". Pulsa para revisar.";
    }
    private void ShowUpdateFailure()
    {
        availableUpdate=null;updateNotice.Content="Actualización: sin verificar";
        updateNotice.ToolTip="No se pudo comprobar GitHub. Pulsa para buscar manualmente.";
    }
    private async Task InstallUpdate(ReleaseCheck release)
    {
        if(diagnostic is not null||externalOperation){status.Text="Termina la operación actual antes de actualizar.";return;}
        if(GamingTuning.Pending() is not null){status.Text="Restaura los ajustes Gaming antes de actualizar.";NavigateRoute(new ConfigMiPC.Core.NavigationRoute("Sesión y requisitos",5,"gaming"));return;}
        if(GuardianStore.Settings().Enabled){status.Text="Desactiva Guardian antes de actualizar.";NavigateRoute(new ConfigMiPC.Core.NavigationRoute("Guardian",5));return;}
        if(System.Windows.MessageBox.Show(this,"¿Descargar y actualizar ConfigMiPC?\n"+release.Notes+"\nSe verificará la integridad, se conservará el ejecutable anterior y se cerrará la aplicación para reiniciarla. No se modifican tus datos.","Actualización disponible",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        bool launched=false;
        await RunDiagnostic("Preparando actualización...",async token=>{
            if(await UpdateActivityGate.Reason(token) is string reason){status.Text="Actualización aplazada: "+reason;return;}
            if(GuardianStore.Settings().Enabled||GamingTuning.Pending() is not null)throw new InvalidOperationException("Desactiva Guardian y restaura Gaming antes de actualizar.");
            var progress=new Progress<(long Done,long Total)>(p=>{if(!token.IsCancellationRequested)ReportDownload(p.Done,p.Total);});
            var stages=new Progress<string>(stage=>{if(!token.IsCancellationRequested)ReportProgress(0,0,stage);});
            var candidate=await PortableUpdater.Prepare(release,progress,token,stages);
            token.ThrowIfCancellationRequested();
            if(await UpdateActivityGate.Reason(token) is string later){status.Text="Actualización aplazada: "+later;return;}
            if(GuardianStore.Settings().Enabled||GamingTuning.Pending() is not null)throw new InvalidOperationException("Guardian o Gaming requieren revisión antes de actualizar.");
            token.ThrowIfCancellationRequested();
            status.Text="Preparando reinicio para actualizar.";
            // Keep the foreground reservation and operation lease through helper launch.
            PortableUpdater.StartHelper(candidate);launched=true;
        },deferDuringGaming:true);
        if(launched)System.Windows.Application.Current.Shutdown();
    }
}
