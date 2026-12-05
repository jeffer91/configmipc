using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private void SetupView()
    {
        AddText("Asistente Configurar todo", 22, true);
        AddText("Paso 1: guarda tu unidad secundaria. Paso 2: prepara las carpetas y accesos web. Los pasos siguientes requieren revisión individual; no se modifican documentos existentes.");
        var grid = MakeGrid(Array.Empty<SetupEntry>(), [("Elemento", "Name"), ("Ruta", "Path"), ("Estado", "State")]);
        content.Children.Add(grid);
        string? root = null, volume = null;
        AddButton("Vista previa de carpetas", () =>
        {
            var target = PreferredPaths.Target();
            root = target.Root;
            volume = MigrationNative.VolumeId(root);
            grid.ItemsSource = SetupService.Preview();
        });
        var shortcuts = new CheckBox { Content = "Crear accesos gratuitos a Word, Excel, ChatGPT, Claude y WhatsApp", IsChecked = true, Margin = new Thickness(0, 8, 0, 8) };
        content.Children.Add(shortcuts);
        AddAsyncButton("Autorizar creación de estructura", async () =>
        {
            if (root is null || volume is null)
            {
                status.Text = "Realiza la vista previa primero.";
                return;
            }
            var r = root;
            var v = volume;
            var web = shortcuts.IsChecked == true;
            if (System.Windows.MessageBox.Show(this, $"¿Crear las carpetas propuestas en {r} y los accesos seleccionados? No se moverán ni sobrescribirán archivos.", "Configurar todo", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Preparando estructura...", async token => { grid.ItemsSource = await Task.Run(() => SetupService.Create(r, v, web, token), token); });
        });
        AddButton("Cancelar", () => diagnostic?.Cancel());
        foreach (var step in new[] { (11, "3. Configurar carpetas personales y descargas"), (10, "4. Revisar ubicación de programas"), (12, "5. Configurar caché compatible"), (5, "6. Activar Guardian"), (20, "7. Crear respaldo"), (19, "8. Revisar seguridad") })
        {
            var i = step.Item1 - 1;
            AddButton(step.Item2, () => menu.SelectedIndex = i);
        }
        AddText("Tras crear la estructura, abre el paso 3 para redirigir las seis carpetas personales convencionales, conservando archivos anteriores. Las sincronizadas o no convencionales requieren revisión manual.");
    }
}
