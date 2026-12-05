using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private bool openDestinationChecks;
    private void DestinationVerificationWorkspace()
    {
        AddText("Compara carpetas personales y variables compatibles con referencias autorizadas. Una coincidencia no acredita el destino efectivo de todas las escrituras. Las preferencias importadas requieren comprobar la identidad de la unidad.");
        var result = MakeGrid(Array.Empty<DestinationCheck>(), [("Ajuste", "Name"), ("Esperado", "Expected"), ("Actual", "Actual"), ("Estado", "Status"), ("Detalle", "Detail")]);
        result.MaxHeight = 320;
        content.Children.Add(result);
        var summary = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent };
        content.Children.Add(summary);
        void Show(DestinationCheck[] checks)
        {
            result.ItemsSource = checks;
            summary.Text = $"{checks.Count(x => x.Status == "Configuración coincide")} coincidencias comprobadas · {checks.Count(x => x.Alert)} ajustes por revisar · {checks.Count(x => !x.Alert && x.Status != "Configuración coincide")} sin referencia o comprobación.";
        }
        AddAsyncButton("Verificar destinos", async () => await RunDiagnostic("Comprobando rutas y variables...", async token => Show(await Task.Run(() => { token.ThrowIfCancellationRequested(); return DestinationVerification.Read(); }, token)), deferDuringGaming: true));
        AddMutationButton("Recordar ajuste seleccionado si coincide", () =>
        {
            if (result.SelectedItem is not DestinationCheck check)
            {
                status.Text = "Selecciona un ajuste.";
                return;
            }
            if (MessageBox.Show(this, $"¿Recordar el destino {check.Expected} para {check.Name}? No se aplicarán cambios de Windows.", "Autorizar referencia", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            DestinationVerification.Remember(check.Id, check.Expected);
            Show(DestinationVerification.Read());
        });
        AddMutationButton("Dejar de vigilar referencia seleccionada", () =>
        {
            if (result.SelectedItem is not DestinationCheck check)
            {
                status.Text = "Selecciona un ajuste.";
                return;
            }
            if (MessageBox.Show(this, "¿Dejar de comparar esta referencia? Las alertas generales de espacio y seguridad continúan.", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            DestinationVerification.StopTracking(check.Id);
            Show(DestinationVerification.Read());
        });
        AddButton("Configurar carpetas personales", () => NavigateRoute(new("Descargas", 11)));
        AddButton("Configurar cachés compatibles", () => NavigateRoute(new("Cachés", 12)));
        AddText("Los destinos guiados (juegos, grabaciones y programas) conservan comprobaciones declaradas, no verificaciones automáticas. Guardian no vuelve a aplicar ajustes por su cuenta.");
    }
}
