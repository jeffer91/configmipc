using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private void CleanupView()
    {
        AddText("Borra temporales (.tmp) de más de siete días. No toca descargas, documentos ni archivos del sistema.");
        AddText("Para los demás temporales y los restos de Windows Update, usa la herramienta de Windows.");
        AddButton("Abrir almacenamiento de Windows", () => Process.Start(new ProcessStartInfo("ms-settings:storagesense") { UseShellExecute = true }));
        var report = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
        content.Children.Add(report);
        var grid = MakeGrid(Array.Empty<ReviewFile>(), [("Ruta", "Path"), ("MB", "SizeMB"), ("Modificado UTC", "ModifiedUtc")]);
        content.Children.Add(grid);
        AddAsyncButton("Buscar temporales viejos", async () => await RunDiagnostic("Analizando temporales...", async token =>
        {
            var scan = await Task.Run(() => CleanupService.Scan(token), token);
            token.ThrowIfCancellationRequested();
            grid.ItemsSource = scan.Files;
            report.Text = $"{scan.Files.Length} candidatos · {scan.Files.Sum(x => x.Bytes) / 1048576d:N2} MB lógicos · {scan.Skipped} omitidos" + (scan.Partial ? " · parcial" : "");
        }, deferDuringGaming: true));
        AddAsyncButton("Borrar todos los encontrados", async () =>
        {
            var items = grid.ItemsSource.OfType<ReviewFile>().ToArray();
            if (items.Length == 0)
            {
                status.Text = "Primero pulsa «Buscar temporales viejos».";
                return;
            }
            if (!Ask("Borrar temporales", $"¿Borrar para siempre {items.Length:N0} temporales viejos ({SizeText(items.Sum(x => x.Bytes))})?\n\nLos que estén en uso se conservan."))
                return;
            await RunDiagnostic("Borrando temporales…", async token =>
            {
                var result = await Task.Run(() => SafetyGate.Confirmed(() => CleanupService.RemoveTemps(items, token)), token);
                status.Text = $"{result.Removed:N0} temporales borrados · {SizeText(result.Bytes)}" + (result.Kept > 0 ? $" · {result.Kept:N0} conservados porque están en uso o cambiaron" : "") + ".";
            }, deferDuringGaming: true);
            RefreshView();
        });
        AddAsyncButton("Borrar solo el seleccionado", async () =>
        {
            if (grid.SelectedItem is not ReviewFile item)
            {
                status.Text = "Selecciona un temporal.";
                return;
            }
            if (System.Windows.MessageBox.Show(this, $"¿Eliminar definitivamente {item.Path} ({item.SizeMB:N2} MB)? Puede afectar a una aplicación si aún lo necesita. No se enviará a la papelera.", "Confirmar retiro", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Validando temporal...", async token =>
            {
                var result = await Task.Run(() => SafetyGate.Confirmed(() => CleanupService.RemoveTemp(item, token)), token);
                grid.ItemsSource = Array.Empty<ReviewFile>();
                report.Text = result.State + ". Realiza un nuevo análisis.";
            }, deferDuringGaming: true);
        });
        AddButton("Cancelar análisis u operación", () => diagnostic?.Cancel());
        AddText("Últimas operaciones de limpieza", 18, true);
        AddGrid(CleanupService.History(), [("Fecha", "Date"), ("Tipo", "Action"), ("Ruta", "Path"), ("Estado", "State"), ("Copia conservada", "KeptPath"), ("Detalle", "Detail")]);
        AddButton("Actualizar historial", Render);
    }
    private void DuplicatesView()
    {
        AddText("Busca archivos personales compatibles de al menos 1 MB en carpetas personales de Windows y carpetas personales conocidas de la unidad preferida. Agrupa primero por tamaño y luego por SHA-256; excluye enlaces y archivos especiales.");
        AddText("La igualdad del contenido no significa que dos rutas sean intercambiables. Comprueba dependencias, permisos, fechas y respaldos antes de retirar una copia.");
        var report = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
        content.Children.Add(report);
        var grid = MakeGrid(Array.Empty<DuplicateItem>(), [("Grupo", "Group"), ("Ruta", "Path"), ("MB", "SizeMB"), ("Modificado", "Modified")]);
        content.Children.Add(grid);
        DuplicateItem? keep = null;
        var keepText = new TextBlock { Text = "Copia a conservar: ninguna.", TextWrapping = TextWrapping.Wrap };
        content.Children.Add(keepText);
        AddAsyncButton("Buscar duplicados sin eliminar", async () => await RunDiagnostic("Buscando duplicados...", async token =>
        {
            keep = null;
            keepText.Text = "Copia a conservar: ninguna.";
            grid.ItemsSource = Array.Empty<DuplicateItem>();
            var progress = new Progress<string>(s => { if (!token.IsCancellationRequested) status.Text = s; });
            var scan = await Task.Run(() => DuplicateService.Scan(token, progress), token);
            token.ThrowIfCancellationRequested();
            grid.ItemsSource = scan.Items;
            report.Text = $"{scan.Items.Select(x => x.Group).Distinct().Count()} grupos · {scan.Items.Length} archivos · {scan.CandidateBytes / 1048576d:N2} MB lógicos potenciales · {scan.Examined} entradas · {scan.Skipped} omitidos" + (scan.Partial ? " · resultado parcial" : "");
        }, deferDuringGaming: true));
        AddButton("Marcar archivo seleccionado para conservar", () =>
        {
            if (grid.SelectedItem is not DuplicateItem item)
            {
                status.Text = "Selecciona una copia.";
                return;
            }
            keep = item;
            keepText.Text = "Conservar: " + item.Path;
        });
        AddAsyncButton("Retirar otra copia seleccionada", async () =>
        {
            if (grid.SelectedItem is not DuplicateItem item || keep is null || item.Group != keep.Group || item.Path == keep.Path)
            {
                status.Text = "Selecciona una copia distinta del grupo que conservarás.";
                return;
            }
            var chosen = keep;
            if (System.Windows.MessageBox.Show(this, $"¿Eliminar definitivamente {item.Path} y conservar {chosen.Path}? Se revalidará el contenido. No se envía a papelera y no garantiza recuperar dependencias o metadatos.", "Confirmar duplicado", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Revalidando ambas copias...", async token =>
            {
                var result = await Task.Run(() => SafetyGate.Confirmed(() => DuplicateService.RemoveDuplicate(item, chosen, token)), token);
                keep = null;
                keepText.Text = "Copia a conservar: ninguna.";
                grid.ItemsSource = Array.Empty<DuplicateItem>();
                report.Text = result.State + ". Ejecuta nuevamente la búsqueda.";
            }, deferDuringGaming: true);
        });
        AddButton("Cancelar", () => diagnostic?.Cancel());
        AddText("Límites: 25.000 entradas, 90 segundos de enumeración, 8 GB de contenido y 120 segundos de comprobación aproximados; hasta 1.000 resultados. No hay limpieza autónoma.");
    }
}
