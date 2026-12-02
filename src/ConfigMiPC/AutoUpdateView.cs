using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ConfigMiPC.Modules;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private readonly Button updateNotice=new(){Content="Actualización disponible · revisar",Visibility=Visibility.Collapsed,Padding=new Thickness(10,6,10,6),Margin=new Thickness(3)};
    private DispatcherTimer? updateTimer;
    private ReleaseCheck? availableUpdate;
    private bool checkingUpdate;
    private void ConfigureUpdates()
    {
        updateNotice.Click+=async(_,_)=>{try{if(availableUpdate is not null)await InstallUpdate(availableUpdate);}catch(Exception ex){status.Text="Actualización no completada: "+ex.Message;}};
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
        checkingUpdate=true;
        try
        {
            var release=await UpdateService.Check(CancellationToken.None);
            availableUpdate=release is {Different:true}?release:null;
            updateNotice.Visibility=availableUpdate is null?Visibility.Collapsed:Visibility.Visible;
        }
        catch{ /* network failure is not a reason to interrupt the user */ }
        finally{checkingUpdate=false;}
    }
    private async Task InstallUpdate(ReleaseCheck release)
    {
        if(diagnostic is not null||externalOperation){status.Text="Termina la operación actual antes de actualizar.";return;}
        if(await UpdateActivityGate.Reason(CancellationToken.None) is string reason){status.Text="Actualización aplazada: "+reason;return;}
        if(GamingTuning.Pending() is not null){status.Text="Restaura los ajustes Gaming antes de actualizar.";menu.SelectedIndex=4;return;}
        if(GuardianStore.Settings().Enabled){status.Text="Desactiva Guardian antes de actualizar.";menu.SelectedIndex=4;return;}
        if(System.Windows.MessageBox.Show(this,"¿Descargar y actualizar ConfigMiPC?\n"+release.Notes+"\nSe verificará la integridad, se conservará el ejecutable anterior y se cerrará la aplicación para reiniciarla. No se modifican tus datos.","Actualización disponible",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        PreparedUpdate? prepared=null;
        await RunDiagnostic("Descargando actualización...",async token=>{
            var progress=new Progress<(long Done,long Total)>(p=>{
                if(!token.IsCancellationRequested)ReportDownload(p.Done,p.Total);
            });
            var stages=new Progress<string>(stage=>{if(!token.IsCancellationRequested)ReportProgress(0,0,stage);});
            var candidate=await PortableUpdater.Prepare(release,progress,token,stages);
            token.ThrowIfCancellationRequested();prepared=candidate;
        });
        if(prepared is null)return;
        if(OperationActive){status.Text="Otra operación está activa. Revisa la actualización nuevamente.";return;}
        externalOperation=true;content.IsEnabled=false;
        bool launched=false;
        try
        {
            if(await UpdateActivityGate.Reason(CancellationToken.None) is string later){status.Text="Actualización aplazada: "+later;return;}
            if(GuardianStore.Settings().Enabled||GamingTuning.Pending() is not null){status.Text="Guardian o Gaming requieren revisión antes de actualizar.";return;}
            status.Text="Preparando reinicio para actualizar.";
            await Task.Run(()=>PortableUpdater.StartHelper(prepared));launched=true;
        }
        finally{externalOperation=false;content.IsEnabled=true;if(!launched)ApplyDeferredNavigation();}
        if(launched)System.Windows.Application.Current.Shutdown();
    }
}
