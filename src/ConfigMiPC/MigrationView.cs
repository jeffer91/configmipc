using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private string? migrationInput;
    private void MigrationView()
    {
        AddText(
            "Traslado asistido individual: primero copia y verifica, después autoriza retirar el original. " +
            "Solo archivos personales compatibles en NTFS. No se trasladan programas.");
        AddText(
            "Se conservan contenido, creación y última modificación. Los permisos heredados del destino pueden ser diferentes. " +
            "Se rechazan flujos alternativos, archivos especiales, enlaces y archivos bloqueados. " +
            "No se garantiza detectar toda dependencia o sincronización.");
        var path = new TextBox { Margin = new Thickness(0, 8, 0, 8), Text = migrationInput ?? "" };
        migrationInput = null;
        content.Children.Add(path);
        AddButton("Seleccionar archivo", () =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { CheckFileExists = true, Multiselect = false };
            if (dlg.ShowDialog(this) == true)
                path.Text = dlg.FileName;
        });
        var planPanel = new StackPanel();
        content.Children.Add(planPanel);
        AddButton("Vista previa", () =>
        {
            planPanel.Children.Clear();
            var plan = MigrationService.Preview(path.Text);
            planPanel.Children.Add(new TextBlock
            {
                Text =
                    $"Origen: {plan.Source}\n" +
                    $"Destino: {plan.Destination}\n" +
                    $"Tamaño: {plan.Bytes / 1048576d:N2} MB\n" +
                    "La primera operación conserva el original.",
                TextWrapping = TextWrapping.Wrap
            });
            var copy = new Button { Content = "Autorizar copia verificada", Margin = new Thickness(0, 8, 0, 8),
                HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10) };
            copy.Click += async (_, _) =>
            {
                if (System.Windows.MessageBox.Show(this, "¿Crear únicamente esta copia? No se eliminará el original.", "Autorizar copia",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
                copy.IsEnabled = false;
                try
                {
                    await RunDiagnostic("Copiando y verificando SHA-256...", async token =>
                    {
                        var r = await Task.Run(() => MigrationService.CopyVerified(plan, token), token);
                        planPanel.Children.Add(new TextBlock { Text = "Copia verificada. Registro: " + r.Id +
                            ". Revisa la bandeja de traslados antes de autorizar el retiro.", TextWrapping = TextWrapping.Wrap });
                    });
                }
                catch (Exception ex) { status.Text = "No completado: " + ex.Message; }
                finally { copy.IsEnabled = true; }
            };
            planPanel.Children.Add(copy);
        });
        AddAsyncButton("Seleccionar varios archivos para copiar", async () =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { CheckFileExists = true, Multiselect = true };
            if (dlg.ShowDialog(this) != true)
                return;
            if (dlg.FileNames.Length > 50)
            {
                status.Text = "Selecciona hasta 50 archivos por lote.";
                return;
            }
            var plans = dlg.FileNames.Select(MigrationService.Preview).ToArray();
            var details = string.Join("\n", plans.Select(p => $"{p.Source} → {p.Destination}"));
            if (System.Windows.MessageBox.Show(
                this,
                $"¿Autorizar copia de {plans.Length} archivos, {plans.Sum(p => p.Bytes) / 1048576d:N1} MB? " +
                "Se conservan todos los originales.\n" + details,
                "Autorizar lote",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Copiando lote y verificando SHA-256...", async token =>
            {
                int done = 0;
                foreach (var plan in plans)
                {
                    token.ThrowIfCancellationRequested();
                    await Task.Run(() => MigrationService.CopyVerified(plan, token), token);
                    done++;
                    status.Text = $"Copias verificadas: {done}/{plans.Length}";
                }
            });
            Render();
        });
        AddButton("Cancelar operación", () => diagnostic?.Cancel());
        AddText("Registro de operaciones", 19, true);
        MigrationRecords(false);
    }
    private void MigrationRecoveryView()
    {
        AddText("Centro de recuperación", 22, true);
        AddText("Elige qué necesitas recuperar. No se realizan cambios al abrir una herramienta.");
        var choice = new ComboBox { ItemsSource = new[] { "Archivos trasladados", "Temporales residuales", "Rutas de descargas y cachés" },
            SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 260 };
        content.Children.Add(choice);
        var panel = new StackPanel();
        content.Children.Add(panel);
        void ShowRecovery()
        {
            if (OperationActive)
                return;
            panel.Children.Clear();
            int start = content.Children.Count;
            try
            {
                switch (choice.SelectedIndex)
                {
                    case 0:
                        MigrationRecords(true);
                        break;
                    case 1:
                        ResidueRecoveryWorkspace();
                        break;
                    case 2:
                        SettingsRecoveryView();
                        break;
                }
            }
            catch (Exception ex) { OverviewText(panel, "No se pudo consultar: " + ex.Message); }
            finally { while (content.Children.Count > start) { var child = content.Children[start]; content.Children.RemoveAt(start);
                panel.Children.Add(child); } }
        }
        choice.SelectionChanged += (_, _) => ShowRecovery();
        ShowRecovery();
        AddButton("Recuperar preferencias de ConfigMiPC", () => NavigateRoute(new("Respaldos", 20)));
        AddButton("Restaurar ajustes Gaming", () => NavigateRoute(new("Sesión y requisitos", 5, "gaming")));
        AddButton("Restaurar inicio de Windows", () => NavigateRoute(new("Inicio de Windows", 5, "startup")));
    }
    private void MigrationRecords(bool restore)
    {
        var rows = MigrationService.Records();
        var grid = MakeGrid(rows, [("Fecha", "Date"), ("Estado", "Stage"), ("Origen", "Source"), ("Destino", "Destination"), ("MB", "SizeMB"),
            ("Detalle", "Detail")]);
        content.Children.Add(grid);
        AddButton("Actualizar registro", Render);
        AddAsyncButton(restore ? "Recuperar archivo seleccionado" : "Autorizar retiro del original seleccionado", async () =>
        {
            if (grid.SelectedItem is not MigrationRecord r)
            {
                status.Text = "Selecciona un registro.";
                return;
            }
            var prompt = restore
                ? $"¿Recuperar {r.Source} sin sobrescribir y conservando {r.Destination}?"
                : $"¿Retirar definitivamente el original {r.Source}? " +
                  $"Se comprobará nuevamente la copia {r.Destination} y el contenido. " +
                  "No es un respaldo independiente.";
            if (System.Windows.MessageBox.Show(this, prompt, "Autorización específica", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic(restore ? "Recuperando copia..." : "Revalidando original y copia...", async token =>
            {
                var result = await Task.Run(() => restore ? MigrationService.Restore(r.Id, token) : MigrationService.RemoveOriginal(r.Id, token), token);
                grid.ItemsSource = MigrationService.Records();
                status.Text = result.Stage;
            }, deferDuringGaming: true);
        });
        AddText("Las operaciones interrumpidas quedan registradas para revisión. No se borran automáticamente archivos parciales.");
    }
}
