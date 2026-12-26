using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private OneClickReview? improvements;
    private DateTimeOffset reviewedAt;
    private (string Title, string Detail)? homeResult;
    private Action? refreshHome;
    private bool reviewing;

    internal void OpenPage(string page)
    {
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        NavigateRoute(page switch
        {
            "juegos" => new("Modo juego", 5, "games"),
            "espacio" => new("Liberar espacio", 4, "analysis"),
            "programas" => new("Programas de inicio", 10, "start"),
            _ => new("Resumen", 1)
        });
    }
    // Revisión al abrir: solo lee, no bloquea la ventana y espera si hay un juego.
    private async Task ReviewInBackground()
    {
        if (!IsLoaded)
        {
            Loaded += async (_, _) => await ReviewInBackground();
            return;
        }
        if (reviewing || OperationActive || improvements is not null && DateTimeOffset.Now - reviewedAt < TimeSpan.FromMinutes(15) || GamingSession.KnownGameOrRecordingRunning())
            return;
        reviewing = true;
        try
        {
            improvements = await Task.Run(() => OneClick.Review(CancellationToken.None, 15, GamingSession.KnownGameOrRecordingRunning));
            reviewedAt = DateTimeOffset.Now;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { status.Text = "No se pudo revisar el PC: " + ex.Message; }
        finally { reviewing = false; }
        refreshHome?.Invoke();
    }
    private async Task OneClickFlow()
    {
        homeResult = null;
        OneClickReview? review = null;
        await RunDiagnostic("Revisando tu PC…", async token =>
        {
            var progress = StageProgress(token);
            review = await Task.Run(() => OneClick.Review(token, 15, GamingSession.KnownGameOrRecordingRunning, progress), token);
            status.Text = "";
        }, deferDuringGaming: true);
        if (review is null)
        {
            refreshHome?.Invoke();
            return;
        }
        improvements = review;
        var items = review.Items;
        reviewedAt = DateTimeOffset.Now;
        if (items.Length == 0)
        {
            // Nunca «todo bien» si algo no se pudo comprobar.
            homeResult = review.Complete ? ("Revisado: no hay nada que optimizar", $"Terminé a las {DateTime.Now:HH:mm}. Abajo tienes el resultado.")
                : ("No pude revisar todo", "Abajo te digo qué falta.");
            refreshHome?.Invoke();
            return;
        }
        if (ChooseImprovements(items) is not { } accepted)
        {
            status.Text = "No se cambió nada.";
            refreshHome?.Invoke();
            return;
        }
        // Lo que el usuario desmarcó no se vuelve a proponer.
        OneClick.Ignore(items.Where(i => i.Suggested && !accepted.Contains(i)).SelectMany(OneClick.KeysToIgnore));
        OneClickResult? result = null;
        if (accepted.Length > 0)
            await RunDiagnostic("Optimizando…", async token =>
            {
                var progress = StageProgress(token);
                result = await Task.Run(() => OneClick.Apply(accepted, token, progress), CancellationToken.None);
                status.Text = "";
            }, deferDuringGaming: true);
        improvements = null;
        if (result is not null)
            ShowResult(result, result.Cancelled ? "Se detuvo a medias" : result.Done.Length == 0 ? "No se pudo completar" : "Listo, ya está optimizado");
        RefreshView();
    }
    // Resultado visible de la última revisión, una línea por parte.
    private void ShowReview(StackPanel host)
    {
        host.Children.Clear();
        if (improvements is not { } review)
            return;
        foreach (var line in review.Lines)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            if (line.Page is string page)
            {
                var open = LinkButton("Ver", () => { OpenPage(page); return Task.CompletedTask; });
                open.Padding = new Thickness(8, 2, 8, 2);
                System.Windows.Automation.AutomationProperties.SetName(open, "Ver " + line.Area);
                DockPanel.SetDock(open, Dock.Right);
                row.Children.Add(open);
            }
            var (mark, color) = line.State switch
            {
                ReviewState.Good => ("✓", "#15803D"),
                ReviewState.Improve => ("●", "#2563EB"),
                _ => ("!", "#B45309")
            };
            var sign = HomeText(mark, 15, color, true);
            sign.Width = 24;
            sign.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(sign);
            var area = HomeText(line.Area, 14, "#172033", true);
            area.Width = 84;
            area.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(area);
            var text = HomeText(line.Text, 14, "#64748B");
            text.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(text);
            host.Children.Add(row);
        }
    }
    private async Task UndoOneClick()
    {
        if (!Ask("Deshacer", "¿Devolver el PC a como estaba antes de la última optimización?\n\nVuelven los ajustes, los programas de inicio y los archivos movidos. Los temporales borrados no se pueden recuperar."))
            return;
        OneClickResult? result = null;
        await RunDiagnostic("Deshaciendo…", async token =>
        {
            var progress = StageProgress(token);
            result = await Task.Run(() => OneClick.Undo(token, progress), CancellationToken.None);
            status.Text = "";
        }, deferDuringGaming: true);
        improvements = null;
        if (result is not null)
            ShowResult(result, result.Pending.Length == 0 && !result.Cancelled ? "Deshecho" : "Deshecho en parte");
        RefreshView();
    }
    // Debe crearse en el hilo de la ventana, nunca dentro de Task.Run: si no, los avisos llegan desde otro hilo y la app se cierra.
    private IProgress<(int Done, int Total, string Stage)> StageProgress(CancellationToken token)
    {
        Dispatcher.VerifyAccess();
        return new Progress<(int Done, int Total, string Stage)>(p =>
        {
            if (OperationActive && !token.IsCancellationRequested)
                ReportProgress(p.Done, p.Total, p.Stage);
        });
    }
    // Solo para la CI: ventana real, lista real y botones reales. Acepta únicamente la entrada de inicio de prueba y la deshace.
    internal async Task VerifyClicks(string entry)
    {
        static IEnumerable<T> Find<T>(DependencyObject node) where T : DependencyObject
        {
            foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
            {
                if (child is T match)
                    yield return match;
                foreach (var inner in Find<T>(child))
                    yield return inner;
            }
        }
        void Require(bool ok, string what)
        {
            if (!ok)
                throw new InvalidOperationException("Prueba de clics: " + what + $" · título «{homeResult?.Title}» · estado «{status.Text}»");
        }
        async Task Click(string label)
        {
            var button = Find<Button>(content).FirstOrDefault(b => b.Content as string == label && b.Visibility == Visibility.Visible);
            Require(button is not null, "falta el botón " + label);
            button!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                await Task.Delay(500);
                Require(watch.Elapsed < TimeSpan.FromSeconds(120), "no terminó " + label);
            }
            while (OperationActive || OwnedWindows.Count > 0);
            await Task.Delay(500);
        }
        answer = true;
        bool accept = false, seen = false;
        var clicker = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        clicker.Tick += (_, _) =>
        {
            foreach (var dialog in OwnedWindows.OfType<Window>().Where(w => w.IsLoaded).ToArray())
            {
                foreach (var box in Find<CheckBox>(dialog))
                    box.IsChecked = System.Windows.Automation.AutomationProperties.GetName(box).StartsWith(entry + ":", StringComparison.Ordinal);
                seen |= Find<CheckBox>(dialog).Any(b => b.IsChecked == true);
                Find<Button>(dialog).Single(b => accept ? b.IsDefault : b.IsCancel).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                if (!accept)
                    dialog.Close();
            }
        };
        clicker.Start();
        try
        {
            await Click("Optimizar");
            Require(seen && improvements is { Lines.Length: 4 } && homeResult is null, "«Ahora no» debe volver a Inicio con el resultado");
            Require(StartupReview.Active().Any(e => e.Name.StartsWith(entry, StringComparison.Ordinal)), "«Ahora no» no debe cambiar nada");
            accept = true;
            await Click("Optimizar");
            Require(homeResult?.Title == "Listo, ya está optimizado", "aceptar debe optimizar");
            Require(!StartupReview.Active().Any(e => e.Name.StartsWith(entry, StringComparison.Ordinal)), "el programa debía salir del inicio");
            await Click("Deshacer lo último");
            Require(homeResult?.Title == "Deshecho" && StartupReview.Active().Any(e => e.Name.StartsWith(entry, StringComparison.Ordinal)), "deshacer debe devolverlo");
            foreach (var page in new[] { "espacio", "programas", "juegos", "inicio" })
            {
                OpenPage(page);
                await Task.Delay(400);
                Require(renderError is null or "", "pantalla " + page + ": " + renderError);
            }
        }
        finally { clicker.Stop(); answer = null; }
    }
    private void ShowResult(OneClickResult result, string title)
    {
        homeResult = (title, string.Join("\n", result.Done.DefaultIfEmpty("No se hizo ningún cambio.")));
        if (result.Pending.Length > 0)
            MessageBox.Show(this, "Esto se quedó como estaba:\n\n" + string.Join("\n\n", result.Pending.Take(8).Select(x => "•  " + x)) +
                (result.Pending.Length > 8 ? $"\n\n…y {result.Pending.Length - 8} más" : ""), "Pendiente", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    // Una sola aceptación: la lista completa, con lo recomendado ya marcado.
    private OneClickItem[]? ChooseImprovements(OneClickItem[] items)
    {
        var dialog = new Window { Owner = this, Title = "Optimizar", Width = 540, SizeToContent = SizeToContent.Height, MaxHeight = 640, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brush("#F8FAFC"), FontFamily = FontFamily, FontSize = 14, Resources = Resources };
        var root = new DockPanel { Margin = new Thickness(22, 18, 22, 18) };
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        head.Children.Add(HomeText("Esto es lo que haré", 20, "#172033", true));
        head.Children.Add(HomeText("Quita la marca de lo que no quieras. Los cambios se pueden deshacer; los temporales borrados, no.", 13, "#64748B"));
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var later = new Button { Content = "Ahora no", IsCancel = true, FontSize = 14, Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 0, 8, 0) };
        var accept = PrimaryButton("Aceptar y optimizar");
        accept.IsDefault = true;
        accept.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(later);
        buttons.Children.Add(accept);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        var list = new StackPanel();
        var boxes = items.Select(item =>
        {
            var words = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
            words.Children.Add(HomeText(item.Title, 15, "#172033", true));
            words.Children.Add(HomeText(item.Detail, 13, "#64748B"));
            var box = new CheckBox { Content = words, IsChecked = item.Suggested, VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = item.Paths is null ? null : string.Join("\n", item.Paths.Take(20)) };
            System.Windows.Automation.AutomationProperties.SetName(box, item.Title);
            list.Children.Add(HomeCard(box, new Thickness(14, 10, 14, 10), new Thickness(0, 0, 6, 8)));
            return (Box: box, Item: item);
        }).ToArray();
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dialog.Content = root;
        return dialog.ShowDialog() == true ? boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Item).ToArray() : null;
    }
}
