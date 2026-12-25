using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private string? migrationInput;
    private void MigrationView()
    {
        AddText("Mueve fotos, videos, música, documentos y comprimidos de C a tu otro disco. Cada archivo se copia y se comprueba antes de quitarlo de C.");
        if (migrationInput is { } suggested)
        {
            migrationInput = null;
            AddAsyncButton("Mover " + System.IO.Path.GetFileName(suggested), () => MoveFiles([suggested]));
        }
        AddAsyncButton("Elegir archivos y moverlos", PickAndMove);
        AddText("Lo que has movido", 19, true);
        MigrationRecords();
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
                        MigrationRecords();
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
    private void MigrationRecords()
    {
        var grid = MakeGrid(MigrationService.Records(), [("Fecha", "Date"), ("Estado", "Stage"), ("Estaba en", "Source"), ("Ahora en", "Destination"), ("MB", "SizeMB"),
            ("Detalle", "Detail")]);
        content.Children.Add(grid);
        async Task Run(string label, Func<MigrationRecord, CancellationToken, MigrationRecord> action, Func<MigrationRecord, string> question)
        {
            if (grid.SelectedItem is not MigrationRecord record)
            {
                status.Text = "Selecciona un archivo de la lista.";
                return;
            }
            if (!Ask(label, question(record)))
                return;
            await RunDiagnostic(label + "…", async token =>
            {
                var result = await Task.Run(() => action(record, token), token);
                grid.ItemsSource = MigrationService.Records();
                status.Text = result.Stage + ".";
            }, deferDuringGaming: true);
        }
        AddAsyncButton("Devolver a C el seleccionado", () => Run("Devolver archivo", (r, token) => MigrationService.Restore(r.Id, token),
            r => $"¿Devolver este archivo a su lugar?\n\n{r.Source}\n\nLa copia de {r.Destination} se conserva. No se sobrescribe nada."));
        AddAsyncButton("Quitar de C el original ya copiado", () => Run("Quitar original",
            (r, token) => SafetyGate.Confirmed(() => MigrationService.RemoveOriginal(r.Id, token)),
            r => $"¿Quitar de C este archivo?\n\n{r.Source}\n\nAntes se comprueba otra vez que la copia es idéntica:\n{r.Destination}"));
    }
}
