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
    private const int StepPace = 700;
    // Pasos a la vista: lo que se está haciendo y, al terminar, lo que se consiguió.
    private readonly SortedDictionary<int, OneClickStep> steps = [];
    private string stepsTitle = "";
    private readonly List<(CheckBox Box, OneClickProblem Problem)> problemBoxes = [];
    private DateTimeOffset problemsShownAt;
    private int reviewVersion;
    private Action<OneClickStep>? stepShown;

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
        var version = reviewVersion;
        try
        {
            var found = await Task.Run(() => OneClick.Review(CancellationToken.None, 15, GamingSession.KnownGameOrRecordingRunning));
            // Si mientras tanto pulsaste un botón, esta lectura ya no vale.
            if (version != reviewVersion)
                return;
            improvements = found;
            reviewedAt = DateTimeOffset.Now;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { status.Text = "No se pudo revisar el PC: " + ex.Message; }
        finally { reviewing = false; }
        refreshHome?.Invoke();
    }
    private async Task RunSteps(string title, Func<CancellationToken, IProgress<OneClickStep>, Task> work)
    {
        reviewVersion++;
        homeResult = null;
        steps.Clear();
        stepsTitle = title;
        quietProgress = true;
        try
        {
            await RunDiagnostic(title, async token =>
            {
                refreshHome?.Invoke();
                await work(token, StepProgress());
                status.Text = "";
            });
        }
        finally { quietProgress = false; }
    }
    // Analizar: solo lee. Muestra cada paso y después los tres problemas más importantes.
    private async Task AnalyzeFlow()
    {
        if (OperationActive)
            return;
        // Jugando también funciona: se centra en el juego y deja lo pesado para después.
        var playing = GamingSession.Playing();
        OneClickReview? review = null;
        improvements = null;
        await RunSteps("Analizando tu PC…", async (token, progress) =>
            review = await Task.Run(() => OneClick.Review(token, 15, playing is null ? GamingSession.KnownGameOrRecordingRunning : null, progress, StepPace, playing), token));
        steps.Clear();
        if (review is null)
            homeResult = ("No terminé de analizar", status.Text);
        else
        {
            improvements = review;
            reviewedAt = DateTimeOffset.Now;
            if (review.Problems.Length == 0 && review.BrakedAt is null)
                homeResult = playing is not null && review.Complete ? ("Puedes seguir jugando", review.Lines.Any(l => l.State == ReviewState.Manual) ? "No hay nada que corregir. Abajo tienes un consejo." : "No hay nada que corregir ahora.")
                    : !review.Complete ? ("No pude revisar todo", "Abajo te digo qué falta.")
                    : review.Lines.Any(l => l.State == ReviewState.Manual && l.Area == "Disco C") ? ("Revisa el disco C", "Abajo te explico qué pasa.")
                    : review.Lines.Any(l => l.State == ReviewState.Manual) ? ("Nada que corregir", "Abajo tienes un consejo para ir mejor.")
                    : ("Todo está bien", "Analicé tu PC y no hay problemas que corregir.");
        }
        refreshHome?.Invoke();
    }
    // Optimizar: corrige lo que está marcado en pantalla. Si aún no hay nada a la vista, primero analiza.
    private async Task OptimizeFlow()
    {
        if (OperationActive)
            return;
        // Si abriste o cerraste un juego desde el análisis, la lista ya no sirve.
        if (steps.Count > 0 || problemBoxes.Count == 0 || improvements?.Playing != GamingSession.Playing() || DateTimeOffset.Now - problemsShownAt < TimeSpan.FromSeconds(1))
        {
            await AnalyzeFlow();
            return;
        }
        var marked = problemBoxes.Where(b => b.Box.IsChecked == true).Select(b => b.Problem).ToArray();
        if (marked.Length == 0)
        {
            homeResult = ("Marca lo que quieres corregir", "No hay ningún problema marcado abajo.");
            refreshHome?.Invoke();
            return;
        }
        // Lo que el usuario desmarcó no se vuelve a proponer.
        OneClick.Ignore(problemBoxes.Where(b => (b.Problem.Suggested || b.Problem.Items[0].Kind == OneClickKind.Startup) && b.Box.IsChecked != true).SelectMany(b => b.Problem.Items).SelectMany(OneClick.KeysToIgnore));
        var items = marked.SelectMany(p => p.Items).ToArray();
        OneClickResult? result = null;
        await RunSteps("Optimizando tu PC…", async (token, progress) =>
            result = await Task.Run(() => OneClick.Apply(items, token, progress, StepPace), CancellationToken.None));
        improvements = null;
        homeResult = result switch
        {
            null => ("No se pudo optimizar", status.Text),
            { Cancelled: true } => ("Se detuvo a medias", "Abajo ves lo que alcancé a hacer."),
            { Done.Length: 0 } => ("No se pudo corregir", "Abajo te digo por qué. No se cambió nada."),
            { Pending.Length: > 0 } => ("Listo, casi todo corregido", "Abajo ves lo que hice y lo que quedó igual."),
            { Space: { } space } => ("Listo, ya está optimizado", space + " Pulsa Analizar para buscar más."),
            _ => ("Listo, ya está optimizado", "Esto es lo que hice. Pulsa Analizar para buscar más.")
        };
        refreshHome?.Invoke();
    }
    // Tarjeta de Inicio: los pasos en marcha, los problemas encontrados o el resultado del análisis.
    private void ShowSteps(StackPanel host)
    {
        host.Children.Clear();
        problemBoxes.Clear();
        foreach (var step in steps.Values)
        {
            var (mark, color) = step.State switch
            {
                StepState.Running => ("➜", "#2563EB"),
                StepState.Done => ("✓", "#15803D"),
                _ => ("!", "#B45309")
            };
            var row = MarkedRow(mark, color, HomeText(step.Text, 15, step.State == StepState.Running ? "#172033" : "#475569", step.State == StepState.Running));
            row.ToolTip = step.More;
            host.Children.Add(row);
        }
        if (OperationActive)
        {
            var last = steps.Count > 0 ? steps.Values.Last() : null;
            var bar = new ProgressBar { Height = 8, Margin = new Thickness(0, 10, 0, 6), Minimum = 0, Maximum = last?.Total ?? 1, IsIndeterminate = last is null,
                Value = steps.Values.Count(s => s.State != StepState.Running) };
            host.Children.Add(bar);
        }
    }
    private static DockPanel MarkedRow(string mark, string color, UIElement body)
    {
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        var sign = HomeText(mark, 15, color, true);
        sign.Width = 26;
        sign.VerticalAlignment = VerticalAlignment.Top;
        row.Children.Add(sign);
        row.Children.Add(body);
        return row;
    }
    private void ShowReview(StackPanel host)
    {
        host.Children.Clear();
        problemBoxes.Clear();
        if (improvements is not { } review)
            return;
        foreach (var problem in review.Top)
            host.Children.Add(ProblemBox(problem));
        problemsShownAt = DateTimeOffset.Now;
        var more = review.Problems.Length - review.Top.Length;
        if (more > 0)
            host.Children.Add(HomeText(more == 1 ? "Hay 1 más. Saldrá cuando termines con estos." : $"Hay {more} más. Saldrán cuando termines con estos.", 13, "#64748B"));
        // Sin problemas se cuenta todo lo revisado; con problemas, solo lo que no se pudo comprobar.
        foreach (var line in review.Lines.Where(l => review.Problems.Length == 0 || l.State is ReviewState.Unknown or ReviewState.Manual))
        {
            var (mark, color) = line.State == ReviewState.Good ? ("✓", "#15803D") : ("!", "#B45309");
            // Cada aviso lleva a donde se arregla.
            if (line.Page == "procesador" && review.BrakedAt is not null)
                host.Children.Add(LineWithButton(mark, color, $"{line.Area}: {line.Text}", "Hacer la prueba", () => ShowCpuTest()));
            else if (line.Page is "programas" or "espacio" or "juegos")
                host.Children.Add(LineWithButton(mark, color, $"{line.Area}: {line.Text}", "Ver", () => { OpenPage(line.Page); return Task.CompletedTask; }));
            else
                host.Children.Add(MarkedRow(mark, color, HomeText($"{line.Area}: {line.Text}", 14, "#475569")));
        }
    }
    private CheckBox ProblemBox(OneClickProblem problem)
    {
        var words = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
        words.Children.Add(HomeText(problem.Title, 16, "#172033", true));
        words.Children.Add(HomeText(problem.Fix, 13, "#64748B"));
        var paths = problem.Items.SelectMany(i => i.Paths ?? []).Take(20).ToArray();
        var box = new CheckBox { Content = words, IsChecked = problem.Suggested, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 7, 0, 7),
            ToolTip = paths.Length == 0 ? null : string.Join("\n", paths) };
        System.Windows.Automation.AutomationProperties.SetName(box, problem.Title);
        problemBoxes.Add((box, problem));
        return box;
    }
    private DockPanel LineWithButton(string mark, string color, string text, string label, Func<Task> work)
    {
        var body = new DockPanel();
        var button = LinkButton(label, work);
        button.Padding = new Thickness(10, 2, 10, 2);
        button.VerticalAlignment = VerticalAlignment.Top;
        System.Windows.Automation.AutomationProperties.SetName(button, label + ": " + text);
        DockPanel.SetDock(button, Dock.Right);
        body.Children.Add(button);
        body.Children.Add(HomeText(text, 14, "#475569"));
        return MarkedRow(mark, color, body);
    }
    private async Task UndoOneClick()
    {
        if (!Ask("Deshacer", "¿Devolver el PC a como estaba antes de la última optimización?\n\nVuelven los ajustes, los programas de inicio y los archivos movidos. Los temporales borrados no se pueden recuperar."))
            return;
        if (OperationActive)
            return;
        // Devolver archivos o la energía general mientras juegas sí molestaría al juego.
        if (OneClick.LastUndo() is { } last && (last.Settings.Length + last.Files.Length > 0 || last.Hibernation) && GamingSession.Playing() is { } playing)
        {
            homeResult = ("Lo deshago cuando termines", $"Hacerlo ahora podría frenar {playing.Name}. Todo sigue guardado.");
            steps.Clear();
            refreshHome?.Invoke();
            return;
        }
        OneClickResult? result = null;
        await RunSteps("Deshaciendo…", async (token, progress) =>
            result = await Task.Run(() => OneClick.Undo(token, progress, StepPace), CancellationToken.None));
        improvements = null;
        homeResult = result is null ? ("No se pudo deshacer", status.Text)
            : result.Pending.Length == 0 && !result.Cancelled ? ("Deshecho", string.Join(" ", result.Done)) : ("Deshecho en parte", string.Join(" ", result.Done));
        refreshHome?.Invoke();
    }
    // Debe crearse en el hilo de la ventana, nunca dentro de Task.Run: si no, los avisos llegan desde otro hilo y la app se cierra.
    private IProgress<OneClickStep> StepProgress()
    {
        Dispatcher.VerifyAccess();
        return new Progress<OneClickStep>(step =>
        {
            if (!OperationActive)
                return;
            steps[step.Index] = step;
            refreshHome?.Invoke();
            stepShown?.Invoke(step);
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
        async Task Click(string label, int seconds = 120)
        {
            var button = Find<Button>(content).FirstOrDefault(b => b.Content as string == label && b.Visibility == Visibility.Visible);
            Require(button is not null, "falta el botón " + label);
            button!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                await Task.Delay(500);
                Require(watch.Elapsed < TimeSpan.FromSeconds(seconds), "no terminó " + label);
            }
            while (OperationActive || OwnedWindows.Count > 0);
            await Task.Delay(500);
        }
        bool Starts() => StartupReview.Active().Any(e => e.Name.StartsWith(entry, StringComparison.Ordinal));
        var seen = new List<string>();
        void Capture(string name)
        {
            if (Environment.GetEnvironmentVariable("CONFIGMIPC_CAPTURE") is { Length: > 0 } path)
                SaveScreenshot(System.IO.Path.ChangeExtension(path, null) + "-" + name + ".png");
        }
        // Se anota cada paso cuando llega a la pantalla, no por muestreo: una pausa del equipo no debe ocultarlo.
        stepShown = step =>
        {
            if (step.State != StepState.Running || seen.Contains(step.Text))
                return;
            seen.Add(step.Text);
            if (seen.Count is 3)
                Capture("pasos");
        };
        answer = true;
        try
        {
            await Click("Analizar");
            Require(seen.Count >= 7, "analizar debe mostrar todos sus pasos: " + string.Join(" | ", seen));
            Require(improvements is { Lines.Length: 7 or 8 } && problemBoxes.Count is >= 1 and <= 3, "analizar debe mostrar entre uno y tres problemas");
            Require(Starts(), "analizar no debe cambiar nada");
            Capture("problemas");
            improvements = null;
            refreshHome?.Invoke();
            Require(problemBoxes.Count == 0, "sin análisis no hay problemas a la vista");
            await Click("Optimizar");
            Require(Starts() && problemBoxes.Count > 0, "optimizar sin análisis primero debe mostrar los problemas");
            await Task.Delay(1200);
            foreach (var (box, _) in problemBoxes)
                box.IsChecked = false;
            await Click("Optimizar");
            Require(homeResult?.Title == "Marca lo que quieres corregir" && Starts(), "sin nada marcado no debe cambiar nada");
            foreach (var (box, problem) in problemBoxes)
                box.IsChecked = problem.Items.Any(x => x.Startup?.Name.StartsWith(entry, StringComparison.Ordinal) == true);
            Require(problemBoxes.Any(b => b.Box.IsChecked == true), "el programa de prueba debe estar entre los problemas");
            seen.Clear();
            await Click("Optimizar");
            Capture("resultado");
            Require(homeResult?.Title == "Listo, ya está optimizado", "optimizar debe corregir lo marcado");
            Require(seen.Any(x => x.Contains(entry, StringComparison.Ordinal)) && steps.Values.All(x => x.State == StepState.Done), "debe decir qué está haciendo: " + string.Join(" | ", seen));
            Require(!Starts(), "el programa debía salir del encendido");
            await Click("Deshacer lo último");
            Require(homeResult?.Title == "Deshecho" && Starts(), "deshacer debe devolverlo");
            var plugged = true;
            string? verdict = null;
            await ShowCpuTest(() => plugged, (_, _) => new CpuSpeed(plugged ? .8 : 3.2, plugged), text => { plugged = false; if (text is not null) verdict = text; }, 0);
            // Igual que una persona: lee el resultado y pulsa «Entendido»; otra vez, cancela a medias.
            void CloseTest()
            {
                Find<Button>(OwnedWindows[0]).Single(b => b.IsCancel).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Require(OwnedWindows.Count == 0 && IsEnabled, "la prueba del procesador debe cerrarse y devolver la ventana");
            }
            await Task.Delay(1200);
            CloseTest();
            var halfway = ShowCpuTest(() => true, (_, _) => new CpuSpeed(.8, true), _ => { }, 0);
            await Task.Delay(1500);
            Find<Button>(OwnedWindows[0]).Single(b => b.IsCancel).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await halfway;
            Require(OwnedWindows.Count == 0 && IsEnabled, "cancelar la prueba a medias debe devolver la ventana");
            Require(verdict == "Es el cargador o su conexión", "la prueba del procesador debe dar la causa: " + verdict);
            OpenPage("espacio");
            await Task.Delay(400);
            Capture("espacio-antes");
            seen.Clear();
            if (GamingSession.Playing() is null)
            {
                spaceSeconds = 25;
                await Click("Buscar qué liberar", 180);
                Require(space is { Lines.Length: 4 } && seen.Count >= 4 && homeResult is null, "buscar espacio debe terminar y mostrar sus pasos: " + string.Join(" | ", seen));
                Capture("espacio-lista");
                foreach (var (box, _) in problemBoxes)
                    box.IsChecked = false;
                if (problemBoxes.Count > 0)
                {
                    await Click("Liberar espacio");
                    Require(homeResult?.Title == "Marca lo que quieres liberar", "sin nada marcado no se libera nada");
                }
            }
            else
            {
                await Click("Buscar qué liberar");
                Require(homeResult?.Title == "Lo hacemos cuando termines", "jugando, medir el disco espera");
            }
            NavigateRoute(new("Qué hizo la app", 21, "simple"));
            await Task.Delay(300);
            Require(renderError is null or "", "historial: " + renderError);
            Capture("historial");
            foreach (var page in new[] { "espacio", "programas", "juegos", "inicio" })
            {
                OpenPage(page);
                await Task.Delay(400);
                Require(renderError is null or "", "pantalla " + page + ": " + renderError);
                Capture(page);
            }
        }
        finally { stepShown = null; answer = null; }
    }
}
