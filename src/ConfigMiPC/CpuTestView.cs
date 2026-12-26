using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    // Prueba guiada: mide, pide cambiar el cargador, lo detecta sola, vuelve a medir y dice la causa.
    // Los parámetros solo cambian en la prueba automática.
    private async Task ShowCpuTest(Func<bool?>? power = null, Func<bool, CancellationToken, CpuSpeed>? measure = null, Action<string?>? told = null, int settle = 30)
    {
        power ??= WindowsPowerPlatform.Instance.OnAcPower;
        measure ??= (_, token) => CpuTest.Measure(token);
        // La ventana sigue abierta con el resultado después de terminar: cerrarla entonces no debe fallar.
        var stop = new CancellationTokenSource();
        var dialog = new Window { Owner = this, Title = "Prueba del procesador", Width = 520, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush("#F8FAFC"), FontFamily = FontFamily, FontSize = 14, Resources = Resources, Icon = Icon };
        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        var title = HomeText("Midiendo…", 22, "#172033", true);
        var detail = HomeText("Tarda unos segundos.", 15, "#475569");
        detail.Margin = new Thickness(0, 8, 0, 16);
        var bar = new ProgressBar { Height = 8, IsIndeterminate = true };
        var close = new Button { Content = "Cancelar", IsCancel = true, MinHeight = 38, Padding = new Thickness(18, 7, 18, 7), Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => dialog.Close();
        foreach (var part in new UIElement[] { title, detail, bar, close })
            root.Children.Add(part);
        dialog.Content = root;
        dialog.Closed += (_, _) => stop.Cancel();
        IsEnabled = false;
        dialog.Show();
        try
        {
            if (power() is not bool first)
                throw new InvalidOperationException("Este equipo no dice si está enchufado. La prueba es solo para laptops.");
            var one = await Task.Run(() => measure(first, stop.Token), stop.Token);
            title.Text = first ? "Ahora desenchufa el cargador" : "Ahora enchufa el cargador";
            detail.Text = "Lo detecto solo. No cierres esta ventana.";
            told?.Invoke(null);
            while (power() is not bool now || now == first)
                await Task.Delay(500, stop.Token);
            // La laptop tarda un poco en cambiar de velocidad.
            for (int left = settle; left > 0; left--)
            {
                title.Text = "Bien. Espera un momento";
                detail.Text = $"Mido otra vez en {left} segundos.";
                await Task.Delay(1000, stop.Token);
                if (power() == first)
                    throw new InvalidOperationException("El cargador volvió a como estaba. Repite la prueba.");
            }
            title.Text = "Midiendo otra vez…";
            detail.Text = "Tarda unos segundos.";
            var two = await Task.Run(() => measure(!first, stop.Token), stop.Token);
            var verdict = first ? CpuTest.Verdict(one, two) : CpuTest.Verdict(two, one);
            title.Text = verdict.Title;
            detail.Text = verdict.Detail + (first ? "\n\nYa puedes volver a enchufar el cargador." : "");
            LocalHistory.Add("Hecho", "Prueba del procesador", verdict.Title + ".");
            told?.Invoke(verdict.Title);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            title.Text = "No terminé la prueba";
            detail.Text = ex.Message;
        }
        finally
        {
            IsEnabled = true;
            bar.Visibility = Visibility.Collapsed;
            close.Content = "Entendido";
        }
    }
    // Lo que hizo la app, en palabras sencillas y lo último primero.
    private void DoneView()
    {
        var page = SimplePage("Qué hizo la app", "Lo más reciente primero. Solo hace cambios que tú aceptaste.");
        if (OneClick.LastUndo() is { } undo)
            page.Children.Add(SimpleRow("Última optimización", $"{undo.Date:dddd d 'de' MMMM, HH:mm}. Lo borrado no se puede recuperar.", "Deshacer", async () =>
            {
                await UndoOneClick();
                RefreshView();
            }));
        var done = LocalDatabase.Default.Events<HistoryItem>().Where(e => e.Kind == "Hecho").OrderByDescending(e => e.Date).Take(30).ToArray();
        var list = new StackPanel();
        foreach (var item in done)
        {
            var words = new StackPanel();
            words.Children.Add(HomeText(item.State, 14, "#172033"));
            words.Children.Add(HomeText($"{item.Date:d 'de' MMMM, HH:mm} · {item.Subject}", 12, "#64748B"));
            list.Children.Add(MarkedRow("✓", "#15803D", words));
        }
        if (done.Length == 0)
            list.Children.Add(HomeText("Todavía nada. Aquí verás cada cambio.", 14, "#64748B"));
        page.Children.Add(HomeCard(list, new Thickness(20, 12, 20, 12), new Thickness(0, 0, 0, 10)));
    }
}
