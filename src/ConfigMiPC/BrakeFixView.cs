using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    // Inicio deja de avisar en cuanto se comprueba que va bien.
    private void BrakeGone(double? speed)
    {
        remaining = null;
        if (improvements is { } review)
            improvements = review with { BrakedAt = null, Cause = null, Lines = review.Lines.Where(l => l.Page != "procesador").ToArray() };
        homeResult = ("El procesador ya no está frenado", speed is double now ? $"Ahora va a {now:N1} GHz." : "Va a buena velocidad.");
        steps.Clear();
        refreshHome?.Invoke();
    }
    // Un botón: prueba las dos formas, enseña cada paso y dice cuál quedó. Los parámetros solo cambian en la prueba automática.
    private Task ShowBrakeFix(Func<Action<string>, CancellationToken, Task<BrakeFixResult?>>? ask = null, bool? plugged = null, Action<string>? told = null)
    {
        bool real = ask is null;
        var last = real ? BrakeFix.Last() : null;
        ask ??= (say, token) => BrakeWorker.Ask(last?.Chosen, say, token);
        var stop = new CancellationTokenSource();
        var dialog = new Window { Owner = this, Title = "Quitar el freno", Width = 520, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush("#F8FAFC"), FontFamily = FontFamily, FontSize = 14, Resources = Resources, Icon = Icon };
        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        var title = HomeText("Quitar el freno", 22, "#172033", true);
        var detail = HomeText("Pruebo dos formas, mido la velocidad y me quedo con la que funcione. Si ninguna sirve, lo dejo como estaba.\n\nUna de ellas, PawnIO, es gratis y la descargo yo. Windows te pedirá permiso: pulsa «Sí».", 15, "#475569");
        detail.Margin = new Thickness(0, 8, 0, 12);
        var list = new StackPanel();
        var bar = new ProgressBar { Height = 8, IsIndeterminate = true, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
        var buttons = new DockPanel { Margin = new Thickness(-12, 18, 0, 0), LastChildFill = false };
        var start = PrimaryButton("Empezar");
        var close = new Button { Content = "Cancelar", IsCancel = true, MinHeight = 38, Padding = new Thickness(18, 7, 18, 7), Margin = new Thickness(0, 0, 10, 0) };
        close.Click += (_, _) => dialog.Close();
        foreach (var button in new[] { start, close })
        {
            DockPanel.SetDock(button, Dock.Right);
            buttons.Children.Add(button);
        }
        foreach (var part in new UIElement[] { title, detail, list, bar, buttons })
            root.Children.Add(part);
        dialog.Content = root;
        dialog.Closed += (_, _) => stop.Cancel();
        start.Click += async (_, _) =>
        {
            start.Visibility = Visibility.Collapsed;
            bar.Visibility = Visibility.Visible;
            title.Text = "Probando…";
            detail.Text = "Tarda alrededor de un minuto.";
            try
            {
                if ((plugged ?? WindowsPowerPlatform.Instance.OnAcPower()) == false)
                    throw new InvalidOperationException("Enchufa el cargador y vuelve a intentarlo: el freno solo aparece enchufado.");
                // El protector de FC 26 vigila los controladores: con el juego abierto podría cerrarlo.
                if (real && GameList.Running() is { } game)
                    throw new InvalidOperationException($"Primero cierra {GameList.Display(game)}. Es solo para esto: cambiar un controlador con el juego abierto podría cerrarlo.");
                if (real && !(await Task.Run(() => CpuTest.Measure(stop.Token), stop.Token)).Braked)
                {
                    title.Text = "Ahora va bien";
                    detail.Text = "El procesador no está frenado. No hace falta tocar nada.";
                    BrakeGone(null);
                    return;
                }
                var result = await ask(step => Dispatcher.Invoke(() => list.Children.Add(MarkedRow("•", "#2563EB", HomeText(step, 14, "#475569")))), stop.Token)
                    ?? throw new InvalidOperationException("La prueba no dio resultado.");
                if (real)
                {
                    // PawnIO puede seguir instalado de una vez anterior: el botón Deshacer no debe perderse.
                    result = result with { Installed = result.Installed || last?.Installed == true };
                    BrakeFix.Remember(result);
                    if (result.Chosen is not null)
                        BrakeCause.Fixed();
                    LocalHistory.Add("Hecho", "Freno del procesador", result.Chosen is { } way ? $"Quitado con {way}: pasó de {result.Before:N1} a {result.After:N1} GHz." : "Probé dos formas de quitarlo y ninguna pudo. Quedó como estaba.");
                }
                list.Children.Clear();
                foreach (var one in result.Tries)
                {
                    var words = new StackPanel();
                    words.Children.Add(HomeText(char.ToUpper(one.Name[0]) + one.Name[1..], 15, "#172033", true));
                    words.Children.Add(HomeText(one.Why, 14, "#475569"));
                    list.Children.Add(MarkedRow(one.Works ? "✓" : "✗", one.Works ? "#15803D" : "#B91C1C", words));
                }
                title.Text = result.Chosen is null ? "No se pudo quitar" : $"Listo: va a {result.After:N1} GHz";
                detail.Text = result.Chosen is null ? "Ninguna de las dos pudo. Tu PC quedó como estaba. Lo siguiente es probar otro cargador."
                    : $"Antes iba a {result.Before:N1} GHz. Dura hasta que apagues o suspendas la laptop: si vuelve el freno, pulsa otra vez este botón.\n\nAhora prueba a abrir FC 26.";
                if (result.Warning is { } warning)
                    detail.Text += "\n\n" + warning;
                if (result.Installed)
                    buttons.Children.Add(LinkButton("Deshacer", async () =>
                    {
                        await BrakeWorker.Ask(BrakeWorker.UndoWord, _ => { }, CancellationToken.None);
                        BrakeFix.Remember(null);
                        title.Text = "PawnIO ya no está";
                        detail.Text = "Reinicia la laptop y todo queda como antes.";
                        list.Children.Clear();
                    }));
                told?.Invoke(title.Text);
                if (real)
                {
                    if (result.Chosen is not null)
                        BrakeGone(result.After);
                    await RefreshCause();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                title.Text = "No terminé la prueba";
                detail.Text = ex.Message;
                list.Children.Clear();
            }
            finally
            {
                bar.Visibility = Visibility.Collapsed;
                close.Content = "Entendido";
            }
        };
        dialog.ShowDialog();
        return Task.CompletedTask;
    }
}
