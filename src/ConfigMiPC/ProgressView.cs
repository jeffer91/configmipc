using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private readonly ProgressBar operationProgress=new(){Height=8,Minimum=0,Maximum=100,Visibility=Visibility.Collapsed,Margin=new Thickness(12,4,12,2)};
    private readonly TextBlock operationTime=new(){Visibility=Visibility.Collapsed,Margin=new Thickness(12,2,12,4)};
    private readonly Stopwatch operationWatch=new();
    private DispatcherTimer? operationTimer;
    private string operationStage="";
    private int completed,total;
    private void StartProgress(string label)
    {
        operationStage=label;completed=total=0;operationWatch.Restart();
        operationProgress.Visibility=operationTime.Visibility=Visibility.Visible;
        operationProgress.IsIndeterminate=true;
        operationTimer??=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        operationTimer.Tick-=ProgressTick;operationTimer.Tick+=ProgressTick;operationTimer.Start();
        RefreshProgress();
    }
    private void ProgressTick(object? sender,EventArgs e)=>RefreshProgress();
    private void ReportProgress(int done,int count,string stage)
    {
        if(!operationWatch.IsRunning)return;
        completed=done;total=count;operationStage=stage;
        operationProgress.IsIndeterminate=count<=0;
        if(count>0)operationProgress.Value=Math.Clamp(100d*done/count,0,100);
        RefreshProgress();
    }
    private void RefreshProgress()
    {
        var elapsed=operationWatch.Elapsed;
        var count=total>0?$" · {completed}/{total} etapas": "";
        operationTime.Text=$"{operationStage}{count} · {elapsed:hh\\:mm\\:ss} transcurridos · "+(completed>0&&completed<total?"Duración restante variable":"Sin estimación fiable");
    }
    private void FinishProgress()
    {
        operationWatch.Stop();operationTimer?.Stop();operationProgress.IsIndeterminate=false;
        operationProgress.Visibility=Visibility.Collapsed;
        operationTime.Text="Última operación · "+operationWatch.Elapsed.ToString(@"hh\:mm\:ss");
    }
}
