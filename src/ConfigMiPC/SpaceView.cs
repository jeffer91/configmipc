using System.IO;
using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private SpaceReport? space;
    private int spaceSeconds = 900;
    // Espacio: un botón busca y otro libera lo que marques. Los pasos y el resultado salen en la misma tarjeta.
    private void SpaceView()
    {
        var page = new StackPanel { MaxWidth = 820, Margin = new Thickness(18, 22, 18, 12) };
        content.Children.Add(page);
        var title = HomeText("", 30, "#172033", true);
        var detail = HomeText("", 16, "#64748B");
        detail.Margin = new Thickness(0, 4, 0, 18);
        page.Children.Add(title);
        page.Children.Add(detail);
        var search = PrimaryButton("Buscar qué liberar");
        var release = PrimaryButton("Liberar espacio");
        var again = new Button { Content = "Buscar de nuevo", MinHeight = 48, FontSize = 16, Padding = new Thickness(20, 8, 20, 8), Margin = new Thickness(0, 0, 10, 0) };
        foreach (var button in new[] { search, release })
        {
            button.MinHeight = 48;
            button.FontSize = 16;
        }
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        actions.Children.Add(search);
        actions.Children.Add(again);
        actions.Children.Add(release);
        page.Children.Add(actions);
        var lines = new StackPanel();
        var card = HomeCard(lines, new Thickness(22, 12, 18, 12), new Thickness(0, 0, 0, 14));
        page.Children.Add(card);
        object? shown = null;
        void Show()
        {
            var working = quietProgress && OperationActive;
            var last = steps.Count > 0 ? steps.Values.Last() : null;
            var system = working ? null : VolumeService.Read().FirstOrDefault(v => v.IsSystem);
            title.Text = working ? stepsTitle : homeResult?.Title ?? (system is null ? "Espacio" : $"Tienes {SizeText(system.FreeBytes)} libres en C");
            detail.Text = working ? last is null ? "Empezando…" : $"Paso {last.Index + 1} de {last.Total}" : homeResult?.Detail ?? (space is not null ? space.Items.Length > 0
                ? "Marca lo que quieras y pulsa «Liberar espacio»." : space.Lines.Any(l => l.Text.Contains("Se detuvo")) ? "No terminé de buscar. Vuelve a intentarlo cuando no uses el PC." : "Busqué en todo el disco y no hay nada que valga la pena liberar."
                : system is not null && OneClick.Tight(system.FreeBytes, system.TotalBytes) ? "Es poco. Vamos a ver qué se puede liberar." : "Está bien. Si quieres más, busco qué se puede liberar.");
            var found = !working && steps.Count == 0 && space is { Items.Length: > 0 };
            search.Visibility = space is null ? Visibility.Visible : Visibility.Collapsed;
            again.Visibility = space is null ? Visibility.Collapsed : Visibility.Visible;
            release.Visibility = found ? Visibility.Visible : Visibility.Collapsed;
            if (working || steps.Count > 0)
            {
                shown = null;
                card.Visibility = Visibility.Visible;
                ShowSteps(lines);
                return;
            }
            card.Visibility = space is null ? Visibility.Collapsed : Visibility.Visible;
            if (space is null || ReferenceEquals(shown, space))
                return;
            shown = space;
            ShowSpace(lines, space);
        }
        search.Click += async (_, _) => await SpaceFlow(SearchSpace);
        again.Click += async (_, _) => await SpaceFlow(SearchSpace);
        release.Click += async (_, _) => await SpaceFlow(ReleaseSpace);
        refreshHome = Show;
        Show();

        VolumeInfo? target = null;
        try
        {
            target = PreferredPaths.Target();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
        if (target is null)
            page.Children.Add(SimpleRow("Elige un segundo disco", "Hace falta para poder mover archivos fuera de C. Necesita 10 GB libres.", "Elegir", () => Open(new("Configuración inicial", 3))));
        else
        {
            var letter = HomeSummary.Letter(target);
            page.Children.Add(SimpleRow("Mover archivos a " + letter, "Elige tú cuáles: fotos, videos, música o documentos.", "Elegir", PickAndMove));
            if (FoldersOnSystem(VolumeService.Read().FirstOrDefault(v => v.IsSystem)))
                page.Children.Add(SimpleRow("Guardar siempre en " + letter, "Descargas, Documentos, Imágenes y otras carpetas nuevas irán a " + letter + ".", "Configurar", () => Open(new("Descargas", 11))));
        }
        var links = new WrapPanel { Margin = new Thickness(-12, 6, 0, 0) };
        if (target is not null)
            links.Children.Add(LinkButton("Ver o devolver lo movido", () => Open(new("Traslados", 7))));
        if (Hibernation.Removed)
            links.Children.Add(LinkButton("Volver a activar la hibernación", RestoreHibernation));
        page.Children.Add(links);
    }
    private async Task SpaceFlow(Func<Task> flow)
    {
        if (OperationActive)
            return;
        // Medir y mover carga el disco: con un juego o una grabación, espera.
        if (GamingSession.Playing() is { } playing)
        {
            homeResult = ("Lo hacemos cuando termines", $"Medir y limpiar el disco ahora podría frenar {playing.Name}.");
            steps.Clear();
            refreshHome?.Invoke();
            return;
        }
        try
        {
            await flow();
        }
        catch (Exception ex) { homeResult = ("Algo falló", ex.Message); }
        refreshHome?.Invoke();
    }
    private async Task SearchSpace()
    {
        SpaceReport? report = null;
        space = null;
        await RunSteps("Buscando qué liberar…", async (token, progress) =>
            report = await Task.Run(() => OneClick.Space(token, progress, StepPace, spaceSeconds), token));
        steps.Clear();
        space = report;
        if (report is null)
            homeResult = ("No terminé de buscar", status.Text);
    }
    private async Task ReleaseSpace()
    {
        var items = problemBoxes.Where(b => b.Box.IsChecked == true).SelectMany(b => b.Problem.Items).ToArray();
        if (items.Length == 0)
        {
            homeResult = ("Marca lo que quieres liberar", "No hay nada marcado abajo.");
            return;
        }
        OneClickResult? result = null;
        await RunSteps("Liberando espacio…", async (token, progress) =>
            result = await Task.Run(() => OneClick.Apply(items, token, progress, StepPace), CancellationToken.None));
        space = null;
        improvements = null;
        homeResult = result is null ? ("No se pudo liberar", status.Text) : (result.Cancelled ? "Se detuvo a medias" : result.Done.Length == 0 ? "No se pudo liberar" :
            result.Pending.Length > 0 ? "Listo, casi todo" : "Listo", result.Space ?? (result.Done.Length == 0 ? "Abajo te digo por qué." : "Esto es lo que hice."));
    }
    private void ShowSpace(StackPanel host, SpaceReport report)
    {
        host.Children.Clear();
        problemBoxes.Clear();
        foreach (var problem in OneClick.Problems(report.Items).OrderByDescending(p => p.Suggested).ThenByDescending(p => p.Items.Sum(i => i.Bytes)))
            host.Children.Add(ProblemBox(problem));
        problemsShownAt = DateTimeOffset.Now;
        if (report.Items.Length == 0)
            host.Children.Add(MarkedRow("✓", "#15803D", HomeText("No encontré nada que valga la pena liberar.", 15, "#172033", true)));
        foreach (var file in report.Shown)
            host.Children.Add(LineWithButton("●", "#2563EB", file.Text + ". Guárdalo donde quieras y bórralo desde WhatsApp.", "Ver", () =>
            {
                if (File.Exists(file.Path))
                    using (System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{file.Path}\"")) { }
                return Task.CompletedTask;
            }));
        foreach (var line in report.Lines.Where(l => report.Items.Length == 0 || l.State == ReviewState.Unknown))
            host.Children.Add(MarkedRow(line.State == ReviewState.Good ? "✓" : "!", line.State == ReviewState.Good ? "#15803D" : "#B45309", HomeText($"{line.Area}: {line.Text}", 14, "#475569")));
        if (SystemDiskAnalyzer.Current() is { } analysis && SystemDiskAnalyzer.Previous() is { } previous && SystemDiskAnalyzer.Grown(previous, analysis) is { Length: > 0 } grown)
            host.Children.Add(MarkedRow("●", "#2563EB", HomeText($"Desde el {previous.Date:d 'de' MMMM} creció: " + string.Join(" y ", grown.Select(g => $"{Path.GetFileName(g.Path)} (+{SizeText(g.Bytes)})")) + ".", 14, "#475569")));
    }
    private static string SizeText(long bytes) => OneClick.SizeText(bytes);
    private static bool FoldersOnSystem(VolumeInfo? system) => system is not null && DownloadService.Routes.Any(route =>
    {
        try
        {
            return DownloadService.Current(route.Name).StartsWith(system.Root, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return false; }
    });
    private bool? answer;
    private bool Ask(string title, string question) => answer ?? MessageBox.Show(this, question, title, MessageBoxButton.YesNo, MessageBoxImage.Question,
        MessageBoxResult.No) == MessageBoxResult.Yes;
    private async Task RestoreHibernation()
    {
        await RunDiagnostic("Activando la hibernación…", async token =>
        {
            await Task.Run(() => Hibernation.Set(true), token);
            OneClick.Ignore(["hibernacion"]);
            status.Text = "Hibernación activada.";
        }, deferDuringGaming: true);
        improvements = null;
        RefreshView();
    }
    private async Task PickAndMove()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Elige los archivos que quieres mover", CheckFileExists = true, Multiselect = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Filter = "Archivos personales|*.jpg;*.jpeg;*.png;*.gif;*.webp;*.heic;*.bmp;*.tif;*.tiff;*.psd;*.mp4;*.mkv;*.mov;*.avi;*.webm;*.m4v;*.wmv;*.mpg;*.mpeg;*.mp3;*.wav;*.flac;*.m4a;*.ogg;*.aac;*.wma;*.pdf;*.docx;*.xlsx;*.pptx;*.doc;*.xls;*.ppt;*.txt;*.csv;*.rtf;*.odt;*.ods;*.epub;*.zip;*.7z;*.rar;*.iso;*.msi|Todos|*.*" };
        if (dialog.ShowDialog(this) == true)
            await MoveFiles(dialog.FileNames);
    }
    // Único camino para mover: revisa, pregunta una vez, copia, comprueba y retira el original.
    private async Task MoveFiles(string[] paths)
    {
        MigrationPlan[] plans = [];
        SkippedFile[] skipped = [];
        bool ready = false;
        await RunDiagnostic("Revisando archivos…", async token =>
        {
            (plans, skipped) = await Task.Run(() =>
            {
                var target = PreferredPaths.Target();
                if (DiskHealth.Errors(target.Root, token) is > 0 and var errors)
                    throw new IOException($"Windows registró {errors} errores de lectura en {target.Root[..1]} el último mes. No se mueve nada allí para proteger tus archivos.");
                return MigrationService.PreviewMany(paths, token);
            }, token);
            ready = true;
            status.Text = "";
        });
        if (!ready)
            return;
        if (plans.Length == 0)
        {
            ShowPending("No se puede mover ninguno de esos archivos", skipped);
            return;
        }
        var folders = plans.Select(p => Path.GetDirectoryName(p.Destination)!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var names = plans.Take(6).Select(p => "•  " + Path.GetFileName(p.Source) + "  (" + SizeText(p.Bytes) + ")").ToList();
        if (plans.Length > 6)
            names.Add($"…y {plans.Length - 6} más");
        if (!Ask("Mover archivos", $"¿Mover {(plans.Length == 1 ? "este archivo" : $"estos {plans.Length} archivos")} ({SizeText(plans.Sum(p => p.Bytes))})?\n\n" +
            string.Join("\n", names) + "\n\nIrán a: " + string.Join(", ", folders.Take(3)) + (folders.Length > 3 ? "…" : "") +
            (skipped.Length > 0 ? $"\n\n{skipped.Length} no se pueden mover y se quedarán en su sitio." : "") +
            "\n\nCada archivo se copia y se comprueba antes de quitarlo de C. Podrás devolverlo después."))
        {
            status.Text = "No se movió nada.";
            return;
        }
        MoveReport? report = null;
        await RunDiagnostic("Moviendo archivos…", async token =>
        {
            var progress = new Progress<(int Done, int Total, string Name)>(p => { if (!token.IsCancellationRequested && report is null)
                ReportProgress(p.Done, p.Total, "Moviendo " + p.Name); });
            report = await Task.Run(() => MigrationService.MoveMany(plans, token, progress), CancellationToken.None);
        }, deferDuringGaming: true);
        if (report is null)
            return;
        improvements = null;
        RefreshView();
        status.Text = (report.Cancelled ? "Cancelado. " : "") + (report.Moved == 1 ? "1 archivo movido" : $"{report.Moved} archivos movidos") + $" · {SizeText(report.Bytes)} liberados en C.";
        var pending = skipped.Concat(report.Pending).ToArray();
        if (pending.Length > 0)
            ShowPending("Estos archivos se quedaron en su sitio", pending);
    }
    private void ShowPending(string title, SkippedFile[] files) => MessageBox.Show(this, title + ":\n\n" +
        string.Join("\n\n", files.Take(8).Select(f => "•  " + Path.GetFileName(f.Path) + "\n    " + f.Reason)) + (files.Length > 8 ? $"\n\n…y {files.Length - 8} más" : ""),
        "Archivos sin mover", MessageBoxButton.OK, MessageBoxImage.Information);
    // Vuelve a dibujar la pantalla sin perder el mensaje de resultado.
    private void RefreshView()
    {
        var message = status.Text;
        Render();
        status.Text = message;
    }
}
