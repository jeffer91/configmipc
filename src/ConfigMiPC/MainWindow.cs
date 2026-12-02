using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ConfigMiPC.Core;
namespace ConfigMiPC;

public sealed partial class MainWindow : Window
{
    private string? renderError;
    private bool externalOperation;
    private readonly StackPanel content = new() { Margin = new Thickness(28) };
    private readonly ListBox menu = new() { BorderThickness = new Thickness(0), Padding = new Thickness(8), DisplayMemberPath = "Label" };
    private readonly TextBlock status = new() { Margin = new Thickness(12, 8, 12, 8), TextWrapping = TextWrapping.Wrap };
    public MainWindow()
    {
        Title = "ConfigMiPC 1.0 RC11 · Desarrollo";
        Width = 1140; Height = 760; MinWidth = 850; MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brush("#F3F6FA"); FontFamily = new FontFamily("Segoe UI"); FontSize = 14;
        var root = new DockPanel();
        var header = new TextBlock { Text = "ConfigMiPC  |  Windows 11   ·   1.0 RC11 preliminar", FontSize = 23, FontWeight = FontWeights.Bold, Padding = new Thickness(20), Background = Brushes.White };
        DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        status.Text = "Modo asistido: los traslados requieren autorización explícita.";
        var footer=new StackPanel();footer.Children.Add(operationProgress);footer.Children.Add(operationTime);cancelProgress.Click+=(_,_)=>{CancelDiagnostic();status.Text="Cancelación solicitada; espera a que termine la operación actual.";};footer.Children.Add(cancelProgress);footer.Children.Add(status);
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        var navigation=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(10,4,10,4)};
        var home=new Button{Content="Inicio / siguiente paso",Padding=new Thickness(10,6,10,6),Margin=new Thickness(3)};
        home.Click+=(_,_)=>{menu.SelectedIndex=0;Render();};navigation.Children.Add(home);
        var advanced=new Button{Content="Mostrar herramientas avanzadas",Padding=new Thickness(10,6,10,6),Margin=new Thickness(3)};
        advanced.Click+=(_,_)=>{menu.Visibility=menu.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;advanced.Content=menu.Visibility==Visibility.Visible?"Ocultar herramientas avanzadas":"Mostrar herramientas avanzadas";};
        navigation.Children.Add(advanced);navigation.Children.Add(updateNotice);ConfigureUpdates();DockPanel.SetDock(navigation,Dock.Top);root.Children.Add(navigation);
        menu.Visibility=Visibility.Collapsed; menu.Width = 240; menu.Background = Brushes.White; menu.ItemsSource = ModuleCatalog.All;
        menu.SelectionChanged += (_, _) => Render();
        DockPanel.SetDock(menu, Dock.Left); root.Children.Add(menu);
        root.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Closing += (_,e)=>{if(diagnostic is not null||externalOperation){e.Cancel=true;status.Text="Hay una operación activa. Cancela la consulta o termina el instalador antes de cerrar.";}};
        Closed += (_, _) => CancelDiagnostic();
        Content = root; menu.SelectedIndex = 0;
    }
    private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color)!;
    private void AddText(string text, int size = 14, bool bold = false)
    {
        content.Children.Add(new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap, Foreground = Brush("#172033"), Margin = new Thickness(0, 0, 0, 12) });
    }
    private void AddButton(string label, Action action)
    {
        var button = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 8, 0, 12) };
        button.Click += (_, _) => { try { action(); } catch (Exception ex) { status.Text = "No completado: " + ex.Message; } };
        content.Children.Add(button);
    }
    private void AddAsyncButton(string label,Func<Task> action)
    {
        var button=new Button{Content=label,HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(14,8,14,8),Margin=new Thickness(0,8,0,12)};
        button.Click+=async(_,_)=>{button.IsEnabled=false;try{await action();}catch(Exception ex){status.Text="No completado: "+ex.Message;}finally{button.IsEnabled=true;}};
        content.Children.Add(button);
    }
    private void AddMutationButton(string label,Action action)=>AddButton(label,()=>{using var lease=OperationGate.Enter();action();});
    internal void VerifyNavigation(){for(int i=0;i<ModuleCatalog.All.Count;i++){menu.SelectedIndex=i;Render();if(renderError is not null)throw new InvalidOperationException($"Módulo {i+1}: {renderError}");}}
    private void Render()
    {
        if (menu.SelectedItem is not ModuleDefinition module) return;
        CancelDiagnostic();
        renderError=null;
        content.Children.Clear();
        AddText(module.Title, 29, true); AddText(module.Scope);
        try
        {
            switch (module.Id)
            {
                case 1: Dashboard(); break;
                case 2: Hardware(); break;
                case 5: GuardianView(); break;
                case 6: Audit(); break;
                case 7: MigrationView(); break;
                case 8: RulesView(); break;
                case 9: ExceptionsView(); break;
                case 10: ProgramsView(); break;
                case 11: DownloadsView(); break;
                case 12: CacheView(); break;
                case 13: CleanupView(); break;
                case 14: DuplicatesView(); break;
                case 15: PerformanceView(); break;
                case 16: ProfilesView(); break;
                case 17: StartupView(); break;
                case 18: DriversView(); break;
                case 19: SecurityView(); break;
                case 20: BackupView(); break;
                case 21: HistoryView(); break;
                case 23: UpdateView(); break;
                case 24: SettingsView(); break;
                case 22: MigrationRecoveryView(); break;
                case 3: TargetSelector(); SetupView(); break;
                case 4: Storage(); break;
                default: AddText("Pendiente de implementación", 19, true); AddText("La navegación está preparada. Este módulo aún no ejecuta operaciones."); break;
            }
        }
        catch (Exception ex) { renderError=ex.Message; AddText("No se pudo leer el estado: " + ex.Message); }
    }
    private void Dashboard()
    {
        var volumes = VolumeService.Read();
        GuidedSteps(volumes);
        AddText("Estado actual de las unidades", 19, true);
        if (volumes.Count == 0) AddText("No hay unidades locales accesibles.");
        foreach (var v in volumes)
        {
            AddText($"{v.Root} {v.Label} · {v.FreeGB:N2} GB libres de {v.TotalGB:N2} GB" + (v.IsSystem ? " · Sistema" : ""), 16, true);
            content.Children.Add(new ProgressBar { Minimum = 0, Maximum = 100, Value = v.UsedPercent, Height = 12, Margin = new Thickness(0,0,0,8),
                Foreground = v.IsSystem && v.FreeGB < 30 ? Brushes.IndianRed : Brush("#2563EB") });
            AddText($"{v.UsedPercent:N1}% ocupado" + (v.IsSystem && v.FreeGB < 30 ? " · Precaución: menos de 30 GB libres." : ""));
        }
        AddGuardianSummary();
        AddText("Versión candidata: prueba con archivos de ejemplo antes de usar operaciones de retiro.");
        AddText("Consulta Hardware y Auditoría para investigar el almacenamiento.");
        AddButton("Actualizar diagnóstico", Render);
    }
    private void Storage()
    {
        var grid = new DataGrid { ItemsSource = VolumeService.Read(), IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false, HeadersVisibility = DataGridHeadersVisibility.Column };
        foreach (var (title, path) in new[] { ("Unidad","Root"), ("Etiqueta","Label"), ("Formato","Format"), ("Capacidad (GB)","TotalGB"), ("Libre (GB)","FreeGB"), ("Sistema","IsSystem") })
            grid.Columns.Add(new DataGridTextColumn { Header = title, Binding = new System.Windows.Data.Binding(path) });
        content.Children.Add(grid);
        AddText("Solo se muestran unidades locales fijas y disponibles.");
        AddStorageHistory();
        AddButton("Actualizar", Render);
    }
    private void TargetSelector()
    {
        var candidates = VolumeService.Read().Where(v => v.Eligible && v.Format == "NTFS").ToArray();
        TargetPreference? saved = null;
        try { saved = PreferenceStore.Load(); } catch (Exception ex) { AddText("Preferencia no legible: " + ex.Message); }
        var current = saved is null ? null : candidates.FirstOrDefault(v => VolumeService.Matches(v, saved));
        if (saved is not null && current is null) AddText("La unidad guardada ya no está disponible o cambió de identidad. Selecciona una unidad nuevamente.");
        AddText("Selecciona una unidad local NTFS distinta de Windows, con al menos 10 GB libres.");
        var picker = new ComboBox { ItemsSource = candidates, DisplayMemberPath = "Display", SelectedItem = current, Margin = new Thickness(0, 0, 0, 12), MaxWidth = 530, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 300 };
        content.Children.Add(picker);
        if (candidates.Length == 0) AddText("No hay destinos compatibles disponibles. No se realizará ninguna acción.");
        if(candidates.Length==0)AddButton("Abrir Administración de discos (configurar unidad secundaria)",()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("diskmgmt.msc"){UseShellExecute=true}));
        AddMutationButton("Guardar unidad preferida", () =>
        {
            if (picker.SelectedItem is not VolumeInfo selected || selected.Serial is null) { status.Text = "Selecciona una unidad válida."; return; }
            var p = new TargetPreference(selected.Root, selected.Serial, ConfigMiPC.Modules.MigrationNative.VolumeId(selected.Root));
            if (!VolumeService.Read().Any(v => VolumeService.Matches(v, p))) { status.Text = "La unidad cambió o ya no es elegible."; return; }
            PreferenceStore.Save(p);
            status.Text = "Preferencia guardada: " + p.Root + ". No se han trasladado archivos.";
        });
        AddText("Guarda primero la unidad preferida; a continuación revisa el asistente de configuración.");
        AddButton("Volver a detectar unidades", Render);
    }
}
