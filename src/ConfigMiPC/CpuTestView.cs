using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    // Con lo que se acaba de saber, Inicio explica mejor la causa.
    private async Task RefreshCause()
    {
        try
        {
            if (improvements is { BrakedAt: double speed } review)
            {
                var cause = await Task.Run(() => BrakeCause.Now(speed, CancellationToken.None));
                if (ReferenceEquals(review, improvements))
                    improvements = review with { Cause = cause };
            }
            if (remaining is { } old)
            {
                var cause = await Task.Run(() => CpuTest.Measure(CancellationToken.None) is { Braked: true } slow ? BrakeCause.Now(slow.Gigahertz, CancellationToken.None) : null);
                if (ReferenceEquals(old, remaining))
                    remaining = cause;
            }
            if (match is { BrakedAt: not null } played)
            {
                var fresh = await Task.Run(() => MatchRuntime.Explain(played));
                if (ReferenceEquals(played, match))
                    match = fresh;
            }
        }
        catch (Exception ex) { System.Diagnostics.Trace.WriteLine("Causa del freno: " + ex.Message); }
        refreshHome?.Invoke();
    }
    // El reinicio de energía hay que hacerlo a mano: aquí están los pasos.
    private Task ShowPowerReset()
    {
        var dialog = new Window { Owner = this, Title = "Reinicio de energía", Width = 520, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush("#F8FAFC"), FontFamily = FontFamily, FontSize = 14, Resources = Resources, Icon = Icon };
        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        root.Children.Add(HomeText("Reinicio de energía", 22, "#172033", true));
        var intro = HomeText("Se hace una sola vez. No borra nada.", 15, "#475569");
        intro.Margin = new Thickness(0, 6, 0, 12);
        root.Children.Add(intro);
        string[] todo = ["Guarda todo y apaga la laptop.", "Desenchufa el cargador.", "Mantén pulsado el botón de encendido 15 segundos y suéltalo.", "Enchufa el cargador directo a la pared y enciende.", "Abre ConfigMiPC y pulsa Analizar."];
        for (int i = 0; i < todo.Length; i++)
            root.Children.Add(MarkedRow($"{i + 1}.", "#2563EB", HomeText(todo[i], 15, "#172033")));
        var buttons = new DockPanel { Margin = new Thickness(-12, 18, 0, 0), LastChildFill = false };
        var close = PrimaryButton("Entendido");
        close.IsCancel = true;
        close.Click += (_, _) => dialog.Close();
        DockPanel.SetDock(close, Dock.Right);
        buttons.Children.Add(close);
        buttons.Children.Add(LinkButton("Ya lo hice y sigue igual", async () =>
        {
            dialog.Close();
            await Task.Run(BrakeCause.MarkReset);
            await RefreshCause();
        }));
        root.Children.Add(buttons);
        dialog.Content = root;
        dialog.ShowDialog();
        return Task.CompletedTask;
    }
    // Qué falló, por qué y qué hacer, con un solo botón para seguir.
    private DockPanel DiagnosisBlock(Diagnosis problem)
    {
        var words = new StackPanel();
        words.Children.Add(HomeText(problem.What, 16, "#172033", true));
        words.Children.Add(HomeText(problem.WhyText, 14, "#475569"));
        words.Children.Add(HomeText("Qué hacer: " + problem.Fix, 14, "#475569"));
        var row = MarkedRow("✗", "#B91C1C", words);
        if (problem.Next == NextStep.None)
            return row;
        var (label, work) = problem.Next switch
        {
            NextStep.Release => ("Quitar el freno", (Func<Task>)(() => ShowBrakeFix())),
            NextStep.PowerReset => ("Ver pasos", ShowPowerReset),
            NextStep.CpuTest => ("Hacer la prueba", () => ShowCpuTest()),
            _ => ("Ver", () => { OpenPage("juegos"); return Task.CompletedTask; })
        };
        var button = LinkButton(label, work);
        button.Padding = new Thickness(0, 4, 10, 4);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        System.Windows.Automation.AutomationProperties.SetName(button, label + ": " + problem.What);
        words.Children.Add(button);
        return row;
    }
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
            // En la prueba automática las velocidades son inventadas: no se guardan.
            if (told is null)
            {
                BrakeCause.Remember(first ? one : two, first ? two : one);
                await RefreshCause();
            }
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
