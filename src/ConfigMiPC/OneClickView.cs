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
    // Lo que Optimizar no puede arreglar y le toca al usuario.
    private Diagnosis? remaining;
    // Resumen de la última partida, hasta que lo ves.
    private MatchReport? match;
    // Solo cambia en la prueba automática.
    private Func<Task>? releaseBrake;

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
        remaining = null;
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
        match = null;
        MatchRuntime.MarkSeen();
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
        if (steps.Count > 0 || problemBoxes.Count == 0 && improvements?.Cause is null || improvements?.Playing != GamingSession.Playing() || DateTimeOffset.Now - problemsShownAt < TimeSpan.FromSeconds(1))
        {
            await AnalyzeFlow();
            return;
        }
        var marked = problemBoxes.Where(b => b.Box.IsChecked == true).Select(b => b.Problem).ToArray();
        // El freno del procesador es lo primero. Jugando no se interrumpe lo que sí se puede corregir.
        if (improvements?.Cause is { Next: NextStep.Release } && (marked.Length == 0 || improvements.Playing is null))
        {
            await (releaseBrake?.Invoke() ?? ShowBrakeFix());
            if (marked.Length == 0)
                return;
        }
        if (marked.Length == 0)
        {
            homeResult = improvements?.Cause is null ? ("Marca lo que quieres corregir", "Pon ✓ en la casilla de lo que quieras y pulsa Optimizar.")
                : ("Falta algo que te toca a ti", "El procesador no lo puedo arreglar yo ahora. Abajo te digo qué hacer.");
            refreshHome?.Invoke();
            return;
        }
        // Lo que el usuario desmarcó no se vuelve a proponer.
        OneClick.Ignore(problemBoxes.Where(b => (b.Problem.Suggested || b.Problem.Items[0].Kind == OneClickKind.Startup) && b.Box.IsChecked != true).SelectMany(b => b.Problem.Items).SelectMany(OneClick.KeysToIgnore));
        var items = marked.SelectMany(p => p.Items).ToArray();
        OneClickResult? result = null;
        await RunSteps("Optimizando tu PC…", async (token, progress) =>
            result = await Task.Run(() => OneClick.Apply(items, token, progress, StepPace, true), CancellationToken.None));
        improvements = null;
        remaining = result?.Cause;
        homeResult = result switch
        {
            null => ("No se pudo optimizar", status.Text),
            { Cancelled: true } => ("Se detuvo a medias", "Abajo ves lo que alcancé a hacer."),
            { Cause: not null, Done.Length: > 0 } => ("Corregí lo que pude", "Falta algo que te toca a ti. Abajo te digo qué."),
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
        else if (remaining is not null)
            host.Children.Add(DiagnosisBlock(remaining));
    }
    private void ShowMatch(StackPanel host, MatchReport report)
    {
        host.Children.Clear();
        problemBoxes.Clear();
        foreach (var problem in report.Problems)
            host.Children.Add(DiagnosisBlock(problem));
        host.Children.Add(MarkedRow("✓", "#15803D", HomeText(report.Problems.Length == 0 ? "Nada frenó tu juego." : "Lo demás estuvo bien.", 14, "#475569")));
        if (report.Numbers.Length > 0)
            host.Children.Add(HomeText(report.Numbers, 13, "#64748B"));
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
        if (review.Cause is { } cause)
            host.Children.Add(DiagnosisBlock(cause));
        foreach (var problem in review.Top)
            host.Children.Add(ProblemBox(problem));
        problemsShownAt = DateTimeOffset.Now;
        var more = review.Problems.Length - review.Top.Length;
        if (more > 0)
            host.Children.Add(HomeText(more == 1 ? "Hay 1 más. Saldrá cuando termines con estos." : $"Hay {more} más. Saldrán cuando termines con estos.", 13, "#64748B"));
        // Sin problemas se cuenta todo lo revisado; con problemas, solo lo que no se pudo comprobar.
        foreach (var line in review.Lines.Where(l => review.Problems.Length == 0 || l.State is ReviewState.Unknown or ReviewState.Manual).Where(l => review.Cause is null || l.Page != "procesador"))
        {
            var (mark, color) = line.State == ReviewState.Good ? ("✓", "#15803D") : ("!", "#B45309");
            // Cada aviso lleva a donde se arregla.
            if (line.Page is "programas" or "espacio" or "juegos")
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
    // Solo para la CI: el freno del procesador y el resumen de la partida, con datos de ejemplo y botones reales.
    private async Task VerifyDiagnosis(Action<bool, string> require, Action<string> capture, Func<string, Button?> find, Func<Task> analyze)
    {
        bool Says(string text)
        {
            static IEnumerable<TextBlock> Texts(DependencyObject node) => LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()
                .SelectMany(c => c is TextBlock t ? [t] : Texts(c));
            return Texts(content).Any(t => t.IsVisible && t.Text.Contains(text, StringComparison.Ordinal));
        }
        void Press(Button? button, string what)
        {
            require(button is not null, "falta " + what);
            button!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
        OpenPage("inicio");
        await Task.Delay(400);
        homeResult = null;
        steps.Clear();
        // Si hay una revisión en marcha, su resultado no debe tapar el ejemplo.
        reviewVersion++;
        var cause = BrakeCause.Explain(new(.8, true, 100, Trial: new(DateTimeOffset.Now, true, false)));
        improvements = new([], [new("Procesador", "Está frenado: va a 0,8 GHz.", ReviewState.Manual, "procesador")], GamingSession.Playing(), .8, cause);
        refreshHome?.Invoke();
        await Task.Delay(300);
        require(Says("Por qué (probable): La laptop lo frena") && Says("Qué hacer: Haz una vez") && !Says("Es el cargador"), "el freno debe decir qué, por qué y qué hacer");
        capture("frenado");
        // El cuadro de los pasos se cierra solo, como al pulsar «Entendido».
        bool opened = false;
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(1000);
            opened = OwnedWindows.Count == 1;
            if (OwnedWindows.OfType<Window>().FirstOrDefault() is { Content: FrameworkElement body } dialog)
            {
                if (Environment.GetEnvironmentVariable("CONFIGMIPC_CAPTURE") is { Length: > 0 } path)
                {
                    var image = new System.Windows.Media.Imaging.RenderTargetBitmap((int)body.ActualWidth + 48, (int)body.ActualHeight + 40, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    image.Render(body);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                    using var file = System.IO.File.Create(System.IO.Path.ChangeExtension(path, null) + "-pasos-energia.png");
                    encoder.Save(file);
                }
                dialog.Close();
            }
        });
        Press(find("Ver pasos"), "el botón Ver pasos");
        await Task.Delay(300);
        require(opened && OwnedWindows.Count == 0, "los pasos deben abrirse y cerrarse");

        // «Quitar el freno»: se ofrece, enseña los pasos y dice la verdad tanto si funciona como si no.
        improvements = improvements with { Cause = BrakeCause.Explain(new(.8, true, 100, Trial: new(DateTimeOffset.Now, true, false), ResetDone: true, Offer: true)) };
        refreshHome?.Invoke();
        await Task.Delay(300);
        require(find("Quitar el freno") is not null, "falta el botón Quitar el freno");
        // Optimizar también lleva a quitar el freno, aunque no haya ninguna casilla marcada.
        int asked = 0;
        releaseBrake = () => { asked++; return Task.CompletedTask; };
        await Task.Delay(1100);
        Press(find("Optimizar"), "el botón Optimizar");
        await Task.Delay(500);
        releaseBrake = null;
        require(asked == 1 && improvements?.Cause is not null && steps.Count == 0, "Optimizar debe quitar el freno");
        var offered = improvements;
        improvements = offered with { Cause = BrakeCause.Explain(new(.8, true, 100, Trial: new(DateTimeOffset.Now, true, false), ResetDone: true, Tried: true)) };
        refreshHome?.Invoke();
        await Task.Delay(1200);
        Press(find("Optimizar"), "el botón Optimizar");
        await Task.Delay(500);
        require(homeResult?.Title == "Falta algo que te toca a ti" && Says("Ya probé a quitar el freno"), "si no se pudo, Optimizar debe decir qué falta");
        capture("frenado-falta");
        BrakeGone(3.9);
        await Task.Delay(300);
        require(improvements is { BrakedAt: null, Cause: null } && Says("El procesador ya no está frenado") && !Says("El procesador va a"), "al quitar el freno, Inicio debe dejar de avisar");
        homeResult = null;
        improvements = offered;
        refreshHome?.Invoke();
        await Task.Delay(300);
        capture("frenado-quitar");
        async Task Fix(string shot, string expected, BrakeFixResult answer)
        {
            string? said = null;
            _ = Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(800);
                if (OwnedWindows.OfType<Window>().FirstOrDefault() is not { Content: StackPanel body } dialog)
                    return;
                void Shoot(string name)
                {
                    if (Environment.GetEnvironmentVariable("CONFIGMIPC_CAPTURE") is not { Length: > 0 } path)
                        return;
                    var image = new System.Windows.Media.Imaging.RenderTargetBitmap((int)body.ActualWidth + 48, (int)body.ActualHeight + 40, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    image.Render(body);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                    using var file = System.IO.File.Create(System.IO.Path.ChangeExtension(path, null) + "-freno-" + name + ".png");
                    encoder.Save(file);
                }
                if (answer.Chosen is null)
                    Shoot("inicio");
                body.Children.OfType<DockPanel>().Last().Children.OfType<Button>().First().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                await Task.Delay(1500);
                Shoot(shot);
                dialog.Close();
            });
            await ShowBrakeFix(async (say, token) => { say("Pruebo con PawnIO"); await Task.Delay(300, token); return answer; }, true, text => said = text);
            require(said == expected && OwnedWindows.Count == 0, "quitar el freno debe decir cómo quedó: " + said);
        }
        await Fix("no", "No se pudo quitar", new(DateTimeOffset.Now, .8, .8, [new("PawnIO", false, 0, PawnIo.Explain(unchecked((int)0x80070005))), new("el controlador propio", false, 0, OwnDriver.Explain(577))], null));
        await Fix("si", $"Listo: va a {3.9:N1} GHz", new(DateTimeOffset.Now, .8, 3.9, [new("PawnIO", true, 3.9, $"Funciona: va a {3.9:N1} GHz.")], "PawnIO", true));

        var now = DateTimeOffset.Now;
        var samples = Enumerable.Range(0, 160).Select(i => new MatchSample(now.AddSeconds((i - 160) * 30), true, 31, 2592, 70, i == 0 ? .8 : null, GraphicsUse.Fast, 45, 68, VideoUsed: 3000, VideoTotal: 4096,
            Memory: 44, Plugged: true, Watts: -12, Program: "Code", ProgramUse: 14, Disk: "C:", DiskBusy: 5, DiskDelay: 1, Ping: 40, Lost: false)).ToArray();
        LocalDatabase.Default.Write(MatchWatch.ReportKey, MatchReport.Build("FC 26", samples, f => f with { WindowsPercent = 100 }));
        OpenPage("juegos");
        await Task.Delay(300);
        if (GamingSession.Playing() is null)
        {
            require(Says("Tu última partida"), "Juegos debe recordar la última partida");
            capture("juegos-partida");
            MatchRuntime.MarkSeen();
            Press(find("Ver"), "el botón Ver de la partida");
            await Task.Delay(400);
            require(Says("Esto te frenó jugando") && Says("Te frenó el procesador: fue a") && Says("se fue en VS Code") && Says("Lo demás estuvo bien"), "Inicio debe mostrar el resumen de la partida");
            capture("partida");
            await analyze();
            require(MatchRuntime.Unseen() is null && !Says("Esto te frenó jugando"), "al analizar, el resumen ya se vio");
        }
        LocalDatabase.Default.Write<MatchReport?>(MatchWatch.ReportKey, null);
        match = null;
        improvements = null;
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
            Require(verdict == "Se frena al enchufarlo", "la prueba del procesador debe dar la causa: " + verdict);
            await VerifyDiagnosis(Require, Capture, label => Find<Button>(content).FirstOrDefault(b => b.Content as string == label), () => Click("Analizar"));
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
