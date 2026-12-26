using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private DispatcherTimer? gameTimer;
    private Task Open(NavigationRoute route)
    {
        NavigateRoute(route);
        return Task.CompletedTask;
    }
    // Sin vigilante, la propia ventana mantiene el modo juego mientras está abierta.
    private void StartGameMode()
    {
        gameTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        bool ticking = false;
        gameTimer.Tick += async (_, _) =>
        {
            if (ticking)
                return;
            ticking = true;
            try
            {
                var change = await Task.Run(() => GuardianStore.Settings().Enabled ? GameBoostEvent.None : GameBoostRuntime.Tick());
                // La energía va primero; medir la partida puede tardar un momento.
                var report = await Task.Run(() => GuardianStore.Settings().Enabled ? null : MatchRuntime.Tick());
                if (report is not null && !OperationActive && refreshHome is not null)
                {
                    match = report;
                    homeResult = null;
                    steps.Clear();
                }
                if (change != GameBoostEvent.None && !OperationActive && renderedIndex == 4 && guardianSection == "games")
                    Render();
            }
            catch (Exception ex) { System.Diagnostics.Trace.WriteLine("Modo juego: " + ex.Message); }
            finally { ticking = false; }
        };
        gameTimer.Start();
    }
    private void StopGameMode()
    {
        gameTimer?.Stop();
        try
        {
            if (gameTimer is not null && !GuardianStore.Settings().Enabled)
            {
                MatchRuntime.Pause();
                GameBoostRuntime.RestoreNow();
            }
        }
        catch (Exception ex) { System.Diagnostics.Trace.WriteLine("Modo juego: " + ex.Message); }
    }
    private Task EnableCare()
    {
        if (!Ask("Cuidar mi PC", "ConfigMiPC se abrirá con Windows y se quedará junto al reloj.\n\n•  Vigila el PC en silencio, como máximo un aviso al día salvo urgencias.\n" +
            "•  Cuando juegas, sube la energía; al terminar, la deja como estaba.\n•  No borra ni mueve nada por su cuenta.\n\n¿Lo activo?"))
            return Task.CompletedTask;
        GuardianStore.Enable();
        GameBoostRuntime.Default.SetEnabled(true);
        Render();
        status.Text = "Activado. Verás el icono junto al reloj.";
        return Task.CompletedTask;
    }
    private void GamesView()
    {
        var enabled = GameBoostRuntime.Default.Enabled;
        var page = SimplePage("Modo juego", "Cuando abres un juego, tu PC se concentra en él. Al cerrarlo, todo vuelve a como estaba.");
        var care = GuardianStore.Settings().Enabled;
        page.Children.Add(SimpleRow(enabled ? "Activado" : "Desactivado", !enabled ? "Sube la energía al jugar, con el cargador puesto. No toca el juego." :
            care ? "Funciona solo, aunque cierres esta ventana." : "Funciona mientras esta ventana esté abierta.", enabled ? "Desactivar" : "Activar", () =>
        {
            GameBoostRuntime.Default.SetEnabled(!enabled);
            if (enabled)
                GameBoostRuntime.RestoreNow();
            Render();
            return Task.CompletedTask;
        }, primary: !enabled));
        var chosen = CleanPlay.Chosen();
        page.Children.Add(SimpleRow("Jugar limpio", chosen.Length == 0 ? "Elige qué programas cerrar al jugar. Al terminar los vuelvo a abrir."
            : $"Al jugar cierro {OneClick.Names(chosen.Select(GamingApplications.Friendly).ToArray())}. Al terminar los vuelvo a abrir." + (enabled ? "" : " Activa el modo juego para que funcione."),
            chosen.Length == 0 ? "Elegir" : "Cambiar", ChooseCleanPlay));
        if (GameList.Running() is string running)
            page.Children.Add(SimpleRow(GameList.Display(running) + " está abierto", "Puedes cerrar programas que estén usando recursos.", "Cerrar programas", CloseHeavyApps, primary: enabled));
        if (MatchRuntime.Recent() is { } played && GameList.Running() is null)
            page.Children.Add(SimpleRow("Tu última partida", $"{played.Game} · {played.Duration}. {(played.Problems.Length == 0 ? "Tu PC rindió bien." : played.Problems[0].What + ".")}", "Ver", () =>
            {
                MatchRuntime.MarkSeen(false);
                match = null;
                OpenPage("inicio");
                return Task.CompletedTask;
            }));
        var heading = HomeText("Tus juegos", 18, "#172033", true);
        heading.Margin = new Thickness(0, 12, 0, 8);
        page.Children.Add(heading);
        var included = HomeText("Ya incluidos: FC 25, FC 26, FC 27 y PokeMMO.", 14, "#64748B");
        included.Margin = new Thickness(0, 0, 0, 10);
        page.Children.Add(included);
        foreach (var name in GameList.Custom())
            page.Children.Add(SimpleRow(name, "Añadido por ti.", "Quitar", () => { GameList.Remove(name); Render(); return Task.CompletedTask; }));
        page.Children.Add(SimpleRow("Añadir otro juego", "Elige el archivo .exe con el que se abre.", "Elegir", () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Elige el juego", Filter = "Juego|*.exe", CheckFileExists = true };
            if (dialog.ShowDialog(this) == true)
            {
                var name = GameList.Add(dialog.FileName);
                Render();
                status.Text = name + " añadido.";
            }
            return Task.CompletedTask;
        }));
    }
    private Task ChooseCleanPlay()
    {
        var chosen = CleanPlay.Chosen();
        var options = GamingApplications.Closable().Select(a => a.Process).Concat(chosen).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (options.Length == 0)
        {
            status.Text = "Abre los programas que quieras cerrar al jugar y vuelve a pulsar aquí.";
            return Task.CompletedTask;
        }
        var dialog = new Window { Owner = this, Title = "Jugar limpio", Width = 460, SizeToContent = SizeToContent.Height, MaxHeight = 560, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brush("#F8FAFC"), FontFamily = FontFamily, FontSize = 14, Resources = Resources };
        var root = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
        root.Children.Add(HomeText("¿Qué cierro cuando juegues?", 20, "#172033", true));
        root.Children.Add(HomeText("Es como pulsar la X. Si tienes algo sin guardar, el programa te preguntará. Salen los que tienes abiertos ahora.", 13, "#64748B"));
        var boxes = options.Select(p => (Box: new CheckBox { Content = GamingApplications.Friendly(p), IsChecked = chosen.Contains(p, StringComparer.OrdinalIgnoreCase), Margin = new Thickness(0, 10, 0, 0) }, Process: p)).ToArray();
        foreach (var (box, _) in boxes)
            root.Children.Add(box);
        var accept = PrimaryButton("Guardar");
        accept.HorizontalAlignment = HorizontalAlignment.Right;
        accept.Margin = new Thickness(0, 18, 0, 0);
        accept.Click += (_, _) => dialog.DialogResult = true;
        root.Children.Add(accept);
        dialog.Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (dialog.ShowDialog() != true)
            return Task.CompletedTask;
        CleanPlay.Choose(boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Process));
        // Sin el modo juego activado nadie vigila cuándo abres el juego.
        if (CleanPlay.Chosen().Length > 0)
            GameBoostRuntime.Default.SetEnabled(true);
        Render();
        status.Text = "Guardado.";
        return Task.CompletedTask;
    }
    private async Task CloseHeavyApps()
    {
        var apps = await Task.Run(GamingApplications.Closable);
        if (apps.Length == 0)
        {
            status.Text = "No hay programas que valga la pena cerrar.";
            return;
        }
        var dialog = new Window { Owner = this, Title = "Cerrar programas", Width = 440, SizeToContent = SizeToContent.Height, MaxHeight = 560, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brush("#F8FAFC"), FontFamily = FontFamily, FontSize = 14, Resources = Resources };
        var root = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
        root.Children.Add(HomeText("¿Qué cierro?", 20, "#172033", true));
        root.Children.Add(HomeText("Es como pulsar la X. Si tienes algo sin guardar, el programa te preguntará.", 13, "#64748B"));
        var boxes = apps.Select(app => (Box: new CheckBox { Content = $"{app.Name}  ·  {OneClick.SizeText(app.MemoryMB * 1048576)} de memoria", Margin = new Thickness(0, 10, 0, 0) }, app.Process)).ToArray();
        foreach (var (box, _) in boxes)
            root.Children.Add(box);
        var accept = PrimaryButton("Cerrar los marcados");
        accept.HorizontalAlignment = HorizontalAlignment.Right;
        accept.Margin = new Thickness(0, 18, 0, 0);
        accept.Click += (_, _) => dialog.DialogResult = true;
        root.Children.Add(accept);
        dialog.Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (dialog.ShowDialog() != true)
            return;
        var chosen = boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Process).ToArray();
        var asked = await Task.Run(() => chosen.Count(GamingApplications.AskToClose));
        status.Text = asked == 0 ? "No se cerró nada." : asked == 1 ? "Se pidió cerrar 1 programa." : $"Se pidió cerrar {asked} programas.";
    }
    private void StartupHomeView()
    {
        var active = StartupPrograms.Read();
        var page = SimplePage("Programas de inicio", active.Length == 0 ? "Ningún programa se abre solo al encender." :
            "Se abren solos al encender el PC. Cuantos menos haya, antes estará listo.");
        foreach (var program in active.Where(p => p.Advice != StartupAdvice.Keep))
            page.Children.Add(SimpleRow(program.Name, program.Why, "Quitar del inicio", async () =>
            {
                if (!Ask("Programas de inicio", $"¿Dejar de abrir {program.Name} al encender el PC?\n\nEl programa no se desinstala y puedes devolverlo aquí." +
                    (program.Admin ? "\n\nWindows te pedirá permiso de administrador." : "")))
                    return;
                await ChangeStartup("Quitando " + program.Name + "…", () => StartupPrograms.Disable(program));
            }));
        var keep = active.Where(p => p.Advice == StartupAdvice.Keep).ToArray();
        if (keep.Length > 0)
        {
            var list = new StackPanel();
            list.Children.Add(HomeText("Déjalos: hacen falta", 16, "#172033", true));
            foreach (var program in keep)
                list.Children.Add(MarkedRow("✓", "#15803D", HomeText($"{program.Name}: {program.Why}", 14, "#475569")));
            page.Children.Add(HomeCard(list, new Thickness(20, 14, 20, 12), new Thickness(0, 0, 0, 10)));
        }
        var removed = StartupReview.History().Where(b => b.State != "Restaurado" && !active.Any(a => string.Equals(a.Entry?.Name, b.Entry.Name, StringComparison.OrdinalIgnoreCase))).ToArray();
        var others = StartupPrograms.Journal().Where(c => !active.Any(a => a.Id == c.Id)).ToArray();
        if (removed.Length + others.Length > 0)
        {
            var heading = HomeText("Quitados por ti", 18, "#172033", true);
            heading.Margin = new Thickness(0, 12, 0, 8);
            page.Children.Add(heading);
        }
        foreach (var backup in removed)
            page.Children.Add(SimpleRow(StartupReview.KnownName(backup.Entry) ?? backup.Entry.Name, "Ya no se abre solo.", "Devolver", () =>
            {
                StartupReview.Restore(backup);
                OneClick.Ignore(["inicio:" + backup.Entry.Name]);
                improvements = null;
                Render();
                return Task.CompletedTask;
            }));
        foreach (var change in others)
            page.Children.Add(SimpleRow(change.Name, "Ya no se abre solo.", "Devolver", () => ChangeStartup("Devolviendo " + change.Name + "…", () =>
            {
                StartupPrograms.Restore(change.Id);
                OneClick.Ignore(["inicio:" + change.Id]);
            })));
        var links = new WrapPanel { Margin = new Thickness(-12, 6, 0, 0) };
        var unused = new StackPanel();
        page.Children.Add(unused);
        _ = ShowUnused(unused);
        links.Children.Add(LinkButton("Desinstalar programas", () => { WindowsQuery.Open("ms-settings:appsfeatures"); return Task.CompletedTask; }));
        page.Children.Add(links);
    }
    private async Task ShowUnused(StackPanel host)
    {
        UnusedProgram[] programs;
        try
        {
            programs = await Task.Run(() => UnusedPrograms.Read(CancellationToken.None));
        }
        catch (Exception ex) { System.Diagnostics.Trace.WriteLine("Sin usar: " + ex.Message); return; }
        if (programs.Length == 0)
            return;
        var list = new StackPanel();
        list.Children.Add(HomeText("Hace meses que no los abres", 16, "#172033", true));
        list.Children.Add(HomeText("Si ya no los necesitas, puedes desinstalarlos. Tú decides.", 13, "#64748B"));
        foreach (var program in programs)
        {
            var months = Math.Max(3, (int)((DateTime.UtcNow - program.LastUse).TotalDays / 30));
            list.Children.Add(LineWithButton("●", "#2563EB", $"{program.Name}: hace unos {months} meses.", "Desinstalar", () => { WindowsQuery.Open("ms-settings:appsfeatures"); return Task.CompletedTask; }));
        }
        host.Children.Add(HomeCard(list, new Thickness(20, 14, 20, 12), new Thickness(0, 0, 0, 10)));
    }
    private async Task ChangeStartup(string label, Action change)
    {
        await RunDiagnostic(label, async token =>
        {
            await Task.Run(change, token);
            LocalHistory.Add("Hecho", "Programas de inicio", label.TrimEnd('…') + ": listo.");
            status.Text = "Listo.";
        });
        improvements = null;
        RefreshView();
    }
    private void SimpleSettingsView()
    {
        var page = SimplePage("Ajustes", "Lo básico para que la app te cuide.");
        var care = GuardianStore.Settings();
        if (BuildChannel.IsDevelopment)
            page.Children.Add(SimpleRow("Cuidar mi PC en segundo plano", "Solo en la app instalada. Ahora la abriste con npm start.", "Descargar app", () =>
            {
                WindowsQuery.Open("https://github.com/jeffer91/configmipc/releases");
                return Task.CompletedTask;
            }));
        else
            page.Children.Add(SimpleRow("Cuidar mi PC en segundo plano", care.Enabled ? "Activado. Se abre con Windows y vigila en silencio." : "Desactivado.",
                care.Enabled ? "Desactivar" : "Activar", () =>
            {
                if (!care.Enabled)
                    return EnableCare();
                GuardianStore.Disable();
                Render();
                status.Text = "Desactivado. El icono desaparecerá en unos segundos.";
                return Task.CompletedTask;
            }, primary: !care.Enabled));
        page.Children.Add(SimpleRow("Avisos", care.Notifications ? "Como máximo uno al día, salvo urgencias." : "No se muestran.", care.Notifications ? "Silenciar" : "Mostrar", () =>
        {
            GuardianStore.SaveSettings(GuardianStore.Settings() with { Notifications = !care.Notifications });
            Render();
            return Task.CompletedTask;
        }));
        var target = PreferenceStore.Load();
        page.Children.Add(SimpleRow("Disco para guardar", target is null ? "Todavía no has elegido uno." : "Los archivos se mueven a " + target.Root, target is null ? "Elegir" : "Cambiar",
            () => Open(new("Configuración inicial", 3)), primary: target is null));
        page.Children.Add(SimpleRow("Actualizaciones", "Busca si hay una versión nueva.", "Buscar", () => CheckForUpdate(manual: true)));
        var links = new WrapPanel { Margin = new Thickness(-12, 6, 0, 0) };
        links.Children.Add(LinkButton("Qué hizo la app", () => Open(new("Qué hizo la app", 21, "simple"))));
        links.Children.Add(LinkButton("Herramientas avanzadas", () => Open(new("Preferencias", 24))));
        page.Children.Add(links);
    }
}
