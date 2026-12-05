using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private bool openStorageAnomalies;
    private void StorageAnomalyWorkspace()
    {
        AddText("Compara los elementos inmediatos de la raíz del sistema, AppData Local/Roaming, ProgramData y Temp del usuario si están en esa unidad. La primera lectura establece referencia. No se leen contenidos ni se siguen enlaces.");
        var summary = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent };
        content.Children.Add(summary);
        var grid = MakeGrid(Array.Empty<StorageFinding>(), [("Cambio", "Kind"), ("Ruta observada", "Path"), ("Detalle", "Detail"), ("Fecha", "Date")]);
        grid.MaxHeight = 260;
        content.Children.Add(grid);
        void Show(StorageAnomalyReport? r)
        {
            grid.ItemsSource = r?.Findings ?? [];
            summary.Text = r is null ? "Sin revisión registrada." : $"{r.Date:g} · {r.Scopes.Count(x => x.Complete)}/{r.Scopes.Length} alcances consultados completos · {r.Findings.Length} observaciones mostradas." + Environment.NewLine + string.Join(Environment.NewLine, r.Notices) + Environment.NewLine + "Sin hallazgos no significa equipo libre de amenazas.";
        }
        Show(StorageAnomalies.Last());
        AddAsyncButton("Revisar cambios de carpetas", async () => await RunDiagnostic("Comparando metadatos de carpetas...", async token => Show(await Task.Run(() => StorageAnomalies.Capture(token, GamingSession.KnownGameOrRecordingRunning), token)), deferDuringGaming: true));
        AddButton("Abrir Seguridad de Windows", () => WindowsQuery.Open("windowsdefender:"));
        AddText("Si una ruta preocupa, utiliza Protección contra virus y amenazas / Opciones de examen de Microsoft Defender, o el antivirus activo. No abras ni traslades archivos desconocidos. ConfigMiPC no identifica virus, no crea exclusiones, no ejecuta archivos observados y no cambia la protección. Carpetas nuevas u ocultas pueden ser legítimas.");
        AddText("Guardian revisa este alcance una vez al día cuando hay baja carga, con límite aproximado de dos segundos y 400 elementos por carpeta. Una lectura parcial no sustituye la referencia anterior. No es vigilancia continua ni cubre todos los archivos.");
    }
}
