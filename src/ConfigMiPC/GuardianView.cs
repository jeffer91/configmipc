using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private void AddGuardianSummary()
    {
        try
        {
            var settings = GuardianStore.Settings();
            var state = GuardianStore.State();
            AddText("Guardian: " + (!settings.Enabled ? "Desactivado" : state.IsRecent ? state.Status : "Sin actividad reciente"), 19, true);
            if (settings.Enabled && state.IsRecent)
                AddText($"Espacio: {state.SpaceLevel} · {state.Alerts.Length} avisos registrados.");
        }
        catch (Exception ex) { AddText("Estado de Guardian no disponible: " + ex.Message); }
    }
    private void GuardianView()
    {
        var s = GuardianStore.Settings();
        var state = GuardianStore.State();
        AddText(!s.Enabled ? "Desactivado" : state.IsRecent ? state.Status : "Habilitado, sin actividad reciente", 20, true);
        AddText(
            "Guardian funciona en un proceso separado y en la bandeja del sistema. " +
            "El inicio autorizado utiliza el Programador de tareas de Windows, " +
            "con hasta tres reintentos ante fallos. No mueve ni elimina archivos.");
        AddText($"Última actividad: {(state.Heartbeat == default ? "Sin registro" : state.Heartbeat.ToLocalTime().ToString("g"))} · Disco: {state.SpaceLevel}");
        if (state.IsRecent)
            AddText(
                $"Consumo de Guardian: {(state.GuardianCpuPercent is double cpu ? cpu.ToString("N2") + " %" : "Sin muestra")} CPU · " +
                $"{state.GuardianWorkingSetBytes / 1048576d:N1} MB RAM residente.");
        if (state.IsRecent && state.GuardianSessionStarted is not null)
            AddText(
                $"Sesión Guardian desde {state.GuardianSessionStarted:g} · " +
                $"CPU media acumulada: {state.GuardianSessionCpuPercent?.ToString("N3") ?? "Sin muestra"} % · " +
                $"pico RAM muestreado: {state.GuardianPeakSampledBytes / 1048576d:N1} MB · {state.GuardianSamples} muestras. " +
                "Los intervalos por modo se muestran abajo.");
        if (state.IsRecent && state.GuardianModes.Length > 0)
        {
            AddText("Consumo propio por modo (sesión actual; clasificación aproximada)");
            content.Children.Add(MakeGrid(state.GuardianModes, [("Modo", "Mode"), ("Segundos observados", "Seconds"), ("CPU media %",
                "AverageCpu"), ("Pico RAM MB", "PeakMB"), ("Muestras", "Samples")]));
            AddText("Los intervalos con cambios de modo o huecos se clasifican como mixtos; no es una medición continua.");
        }
        if (state.IsRecent)
            AddText($"Actividad de disco: {(state.DiskBusyPercent is double disk ? disk.ToString("N1") + " %" : "Sin muestra")}");
        if (state.LastAudit is not null)
            AddText($"Última auditoría: {state.LastAudit:g}" + (state.AuditPartial ? " (parcial)" : ""));
        if (!string.IsNullOrWhiteSpace(state.Error))
            AddText("Último error: " + state.Error);
        var notifications = new CheckBox { Content = "Mostrar notificaciones agrupadas", IsChecked = s.Notifications, Margin = new Thickness(0, 8, 0, 8) };
        var startup = new CheckBox { Content = "Iniciar Guardian con Windows y recuperar tras fallos", IsChecked = s.StartWithWindows,
            Margin = new Thickness(0, 8, 0, 8) };
        content.Children.Add(notifications);
        content.Children.Add(startup);
        var dailyUpdates = new CheckBox { Content = "Consultar actualizaciones WinGet una vez al día (usa Internet, no instala)",
            IsChecked = s.DailyUpdates, Margin = new Thickness(0, 8, 0, 8) };
        content.Children.Add(dailyUpdates);
        AddText("Última consulta: " + (state.LastUpdateAttempt?.ToLocalTime().ToString("g") ?? "Sin registro") + " · " + state.UpdateReviewStatus);
        content.Children.Add(MakeGrid(state.AvailableUpdates, [("Programa", "Name"), ("Identificador", "Id"), ("Versión instalada", "Version")]));
        AddText(
            "Resultados parciales de la última consulta; comprueba las actualizaciones " +
            "desde cada aplicación o su fuente oficial. ConfigMiPC no las instala.");
        AddText("El espacio libre se evalúa automáticamente según la capacidad del disco.");
        var min = new TextBox { Text = s.MinimumFileMB.ToString(), Width = 100, HorizontalAlignment = HorizontalAlignment.Left };
        AddText("Tamaño mínimo de archivo para recomendaciones, MB (10 a 10.000)");
        content.Children.Add(min);
        AddMutationButton("Habilitar / guardar ajustes", () =>
        {
            if (!int.TryParse(min.Text, out var mb) || mb < 10 || mb > 10000)
                throw new InvalidOperationException("Revisa los límites de las opciones.");
            GuardianStore.Executable();
            if (startup.IsChecked == true && System.Windows.MessageBox.Show(this,
"¿Autorizar el inicio de Guardian con Windows y hasta tres reintentos automáticos ante fallos? No se ejecutará como administrador.",
                "Inicio de Guardian", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            GuardianStore.SetStartup(startup.IsChecked == true);
            GuardianStore.SaveSettings(new(true, false, notifications.IsChecked == true, startup.IsChecked == true, s.AlertGB, mb,
                dailyUpdates.IsChecked == true));
            GuardianStore.Launch(true);
            Render();
            status.Text = "Inicio solicitado. Actualiza para comprobar actividad.";
        });
        AddMutationButton(s.Paused ? "Reanudar" : "Pausar", () =>
        {
            var current = GuardianStore.Settings();
            if (!current.Enabled)
            {
                status.Text = "Guardian está desactivado.";
                return;
            }
            GuardianStore.SaveSettings(current with
            {
                Paused = !current.Paused
            });
            Render();
            status.Text = "Cambio solicitado.";
        });
        AddMutationButton("Desactivar y quitar inicio automático", () => { GuardianStore.Disable(); Render(); status.Text = "Desactivación solicitada."; });
        AddButton("Actualizar estado y avisos", Render);
        AddText(
            $"Cambios pendientes en último registro: {state.PendingEvents.Length} · " +
            $"revisión semanal: {state.LastWeeklyReview:g} · mensual: {state.LastMonthlyReview:g}");
    }
    private void GamingWorkspace()
    {
        AddText("Gaming", 19, true);
        var compatibilityGame = new ComboBox { ItemsSource = new[] { "FC26", "PokeMMO" }, SelectedIndex = 0 };
        content.Children.Add(compatibilityGame);
        var compatibilityGrid = MakeGrid(Array.Empty<CompatibilityRow>(), [("Componente", "Component"), ("Equipo", "Observed"), ("Referencia",
            "Requirement"), ("Resultado", "Result")]);
        content.Children.Add(compatibilityGrid);
        AddAsyncButton("Comprobar requisitos del videojuego", async () => await RunDiagnostic("Consultando hardware local...", async token =>
        {
            var name = (string)compatibilityGame.SelectedItem;
            compatibilityGrid.ItemsSource = await Task.Run(() => GameCompatibility.Read(name), token);
        }));
        AddButton("Consultar requisitos oficiales", () =>
            ConfigMiPC.Core.WindowsQuery.Open((string)compatibilityGame.SelectedItem == "FC26" ? GameCompatibility.FcSource : GameCompatibility.PokeSource));
        AddText("Comparación parcial: no certifica compatibilidad ni FPS. Espacio libre se refiere a una instalación nueva.");
        var games = GamingSession.Detect();
        AddText(GamingSession.Active() ? "Sesión autorizada activa." : "Sin sesión Gaming autorizada.");
        var gameGrid = MakeGrid(games, [("Juego", "Name"), ("Proceso", "Id")]);
        content.Children.Add(gameGrid);
        if (games.Length == 1)
            gameGrid.SelectedIndex = 0;
        AddText("Selecciona el juego y los ajustes. La autorización es válida únicamente para esta sesión.");
        var gamingEnergy = new CheckBox { Content = "Usar plan Alto rendimiento existente" };
        var gamingPriority = new CheckBox { Content = "Elevar prioridad normal del juego a superior a normal" };
        var gamingAutoRestore = new CheckBox { Content = "Autorizar restauración automática al finalizar los juegos (requiere Guardian)", IsChecked = true };
        var gamingAdaptive = new CheckBox { Content = "Diagnóstico ligero automático cada dos minutos durante sesiones autorizadas" };
        content.Children.Add(gamingEnergy);
        content.Children.Add(gamingPriority);
        content.Children.Add(gamingAutoRestore);
        content.Children.Add(gamingAdaptive);
        var profileGame = new ComboBox { ItemsSource = new[] { "FC26", "PokeMMO" }, SelectedIndex = 0 };
        content.Children.Add(profileGame);
        void LoadGamePreference()
        {
            if (profileGame.SelectedItem is not string name)
                return;
            var pref = GamingPreferences.Load(name);
            gamingEnergy.IsChecked = pref.Energy;
            gamingPriority.IsChecked = pref.Priority;
            gamingAutoRestore.IsChecked = pref.AutoRestore;
            gamingAdaptive.IsChecked = pref.AdaptiveReview;
        }
        profileGame.SelectionChanged += (_, _) => LoadGamePreference();
        if (GamingSession.Active() && GamingSession.Current() is { } current)
            profileGame.SelectedItem = GamingPreferences.Canonical(current.Game.Name);
        LoadGamePreference();
        AddMutationButton("Guardar preferencias del videojuego", () =>
        {
            if (profileGame.SelectedItem is not string name)
                return;
            GamingPreferences.Save(name, gamingEnergy.IsChecked == true, gamingPriority.IsChecked == true, gamingAutoRestore.IsChecked == true,
                gamingAdaptive.IsChecked == true);
            status.Text = "Preferencias guardadas. No se aplicaron ajustes.";
        });
        AddText(GamingTuning.Pending() is null ? "Sin ajustes Gaming pendientes de restaurar." : "Hay ajustes Gaming pendientes de restaurar.");
        gameGrid.SelectionChanged += (_, _) =>
        {
            if (gameGrid.SelectedItem is GameIdentity selected)
                profileGame.SelectedItem = GamingPreferences.Canonical(selected.Name);
        };
        if (gameGrid.SelectedItem is GameIdentity initial)
            profileGame.SelectedItem = GamingPreferences.Canonical(initial.Name);
        var activationOutput = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 55 };
        AddAsyncButton("Activar Gaming con una sola autorización", async () =>
        {
            if (gameGrid.SelectedItem is not GameIdentity game)
            {
                status.Text = "Selecciona un juego activo.";
                return;
            }
            if (profileGame.SelectedItem is not string selectedGame || GamingPreferences.Canonical(game.Name) != selectedGame)
            {
                status.Text = "Selecciona el perfil correspondiente.";
                return;
            }
            var preference = new GamingPreference(selectedGame, gamingEnergy.IsChecked == true, gamingPriority.IsChecked == true,
                gamingAutoRestore.IsChecked == true, AdaptiveReview: gamingAdaptive.IsChecked == true);
            var dialog = new Window { Owner = this, Title = "Autorizar sesión Gaming", Width = 560, Height = 470,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var panel = new StackPanel { Margin = new Thickness(16) };
            panel.Children.Add(new TextBlock
            {
                Text =
                    $"Juego: {game.Name}\n" +
                    $"Plan alto rendimiento: {(preference.Energy ? "Sí" : "No")}\n" +
                    $"Prioridad superior a normal: {(preference.Priority ? "Sí" : "No")}\n" +
                    $"Restauración: {(preference.AutoRestore ? "Automática, con Guardian" : "Manual")}\n" +
                    $"Diagnóstico periódico ligero: {(preference.AdaptiveReview ? "Sí, requiere Guardian" : "No")}\n" +
                    "Selecciona solo aplicaciones que puedas cerrar. Guarda primero tus documentos. No se forzará ningún cierre.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            });
            var suggestions = GamingPreferences.Load(game.Name).CloseSuggestions ?? [];
            bool Suggested(GamingApplication app) => suggestions.Contains(app.Name, StringComparer.OrdinalIgnoreCase);
            var picks = GamingApplications.Read().OrderByDescending(Suggested).ThenByDescending(a => a.MemoryMB).Take(20).Select(a => (App: a,
Box: new CheckBox { Content = $"{a.Name} · {a.MemoryMB} MB · PID {a.Id}" + (Suggested(a) ? " · sugerencia recordada" : ""),
                Margin = new Thickness(0, 4, 0, 4) })).ToArray();
            foreach (var pick in picks)
                panel.Children.Add(pick.Box);
            if (picks.Length == 0)
                panel.Children.Add(new TextBlock { Text = "Sin aplicaciones secundarias candidatas." });
            var remember = new CheckBox { Content = "Recordar selección como sugerencia para este juego", Margin = new Thickness(0, 10, 0, 4) };
            panel.Children.Add(remember);
            var accept = new Button { Content = "Autorizar y activar", Margin = new Thickness(0, 12, 0, 4) };
            accept.Click += (_, _) => dialog.DialogResult = true;
            panel.Children.Add(accept);
            var cancel = new Button { Content = "Cancelar", IsCancel = true };
            panel.Children.Add(cancel);
            dialog.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            if (dialog.ShowDialog() != true)
                return;
            var apps = picks.Where(x => x.Box.IsChecked == true).Select(x => x.App).ToArray();
            activationOutput.Text = "Activación en curso...";
            await RunDiagnostic("Activando Gaming...", async token =>
            {
                try
                {
                    activationOutput.Text = await GamingActivation.Activate(game, preference, apps, token, remember.IsChecked == true);
                }
                catch (Exception ex) { activationOutput.Text = "Activación no completada: " + ex.Message +
                    "\nRevisa si hay ajustes pendientes de restauración."; throw; }
            });
            if (activationOutput.Text == "Activación en curso...")
                activationOutput.Text = "No se inició la activación; revisa el estado.";
        });
        content.Children.Add(activationOutput);
        AddAsyncButton("Restaurar ajustes Gaming", async () =>
        {
            if (System.Windows.MessageBox.Show(this, "¿Restaurar los ajustes Gaming registrados?", "Gaming", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Restaurando ajustes Gaming...", async token => { await GamingTuning.Restore(token); status.Text = "Restauración revisada."; });
        });
        AddText("Recuperación de aplicaciones después de jugar", 19, true);
        AddText(
            "Historial de solicitudes de cierre. Verifica el proceso original y vuelve a abrir " +
            "desde Inicio de Windows las aplicaciones que necesites. No se ejecutan rutas ni " +
            "se recuperan documentos automáticamente.");
        var closures = GamingClosureJournal.ReviewOrder(GamingClosureJournal.History());
        AddText($"{closures.Count(GamingClosureJournal.NeedsReview)} solicitudes pendientes de revisión. Se muestran primero las pendientes.");
        var closedGrid = MakeGrid(closures, [("Fecha", "Date"), ("Juego", "Game.Name"), ("Aplicación", "App.Name"), ("Estado", "State")]);
        content.Children.Add(closedGrid);
        closedGrid.SelectionChanged += (_, _) => { if (closedGrid.SelectedItem is GamingClosure row) status.Text = GamingClosureJournal.Review(row); };
        AddMutationButton("Marcar reapertura revisada", () =>
        {
            if (closedGrid.SelectedItem is not GamingClosure row)
            {
                status.Text = "Selecciona un registro.";
                return;
            }
            if (System.Windows.MessageBox.Show(this, "¿Confirmas que ya revisaste si necesitas volver a abrir esta aplicación?",
                "Recuperación Gaming", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            GamingClosureJournal.MarkReviewed(row);
            Render();
        });
        AddText("Diagnóstico adaptativo Gaming", 19, true);
        var gamingReviewOutput = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 90 };
        content.Children.Add(gamingReviewOutput);
        AddAsyncButton("Evaluar carga y recomendar ajustes", async () => await RunDiagnostic("Midiendo carga Gaming durante un segundo...", async token =>
        {
            gamingReviewOutput.Text = await GamingReview.Capture(token);
        }));
        AddText(
            "Captura manual ligera. No aplica ajustes ni mide FPS. " +
            "Compara la misma escena antes y después. Se distingue presión persistente de una muestra aislada.");
        AddText("Aplicaciones secundarias candidatas", 19, true);
        AddText("Guarda tu trabajo antes de cerrar. La memoria mostrada corresponde al proceso visible, no a toda la aplicación.");
        var secondaryGrid = MakeGrid(GamingApplications.Read(), [("Aplicación", "Name"), ("Proceso", "Id"), ("RAM residente MB", "MemoryMB")]);
        content.Children.Add(secondaryGrid);
        AddMutationButton("Solicitar cierre de aplicación seleccionada", () =>
        {
            if (secondaryGrid.SelectedItem is not GamingApplication app)
            {
                status.Text = "Selecciona una aplicación.";
                return;
            }
            if (!GamingSession.Active())
            {
                status.Text = "Autoriza primero una sesión Gaming activa.";
                return;
            }
            if (System.Windows.MessageBox.Show(this, "¿Solicitar el cierre normal de " + app.Name +
"? Guarda tu trabajo. No se forzará el cierre.", "Gaming", MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            status.Text = GamingApplications.RequestClose(app);
        });
        secondaryGrid.SelectionChanged += (_, _) => { if (secondaryGrid.SelectedItem is GamingApplication app) status.Text = GamingApplications.VerifyExit(app);
            };
    }
    private void PerformanceWorkspace()
    {
        AddText("Diagnóstico rápido de rendimiento", 19, true);
        AddText("Captura bajo demanda de tres segundos. Una carga alta no demuestra por sí sola un cuello de botella.");
        var performanceOutput = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 100, AcceptsReturn = true };
        content.Children.Add(performanceOutput);
        AddAsyncButton("Analizar rendimiento y guardar captura", async () => await RunDiagnostic("Midiendo CPU, RAM y disco...", async token =>
        {
            var reading = await Task.Run(() => PerformanceReview.Capture(token), token);
            var previous = PerformanceReview.History().Skip(1).FirstOrDefault();
            performanceOutput.Text = string.Join(Environment.NewLine,
                reading.Findings
                    .Concat(new[] { "Mayor memoria residente (no prueba de causalidad):" })
                    .Concat(reading.Processes)
                    .Concat(new[] { "Mayor CPU durante la captura (estimación):" })
                    .Concat(reading.CpuProcesses ?? [])) +
            (previous is null
                ? ""
                : Environment.NewLine + Environment.NewLine +
                  "Comparación con captura anterior:" + Environment.NewLine +
                  PerformanceReview.Compare(previous, reading));
        }));
        AddAsyncButton("Consultar GPU y sensores disponibles (detallado)", async () =>
            await RunDiagnostic("Consultando contadores y sensores de Windows...", async token =>
        {
            performanceOutput.Text = await PerformanceService.Snapshot(token);
        }));
        AddText("La consulta detallada usa proveedores de Windows. Las zonas térmicas ACPI no identifican necesariamente la temperatura de CPU o GPU.");
        AddText("Historial de capturas: compara solo cargas de trabajo equivalentes.");
        var readings = PerformanceReview.History();
        content.Children.Add(MakeGrid(readings, [("Fecha", "Date"), ("CPU %", "Cpu"), ("RAM %", "Memory"), ("Disco C/D %", "Disk")]));
        AddText("Aprender de una optimización", 19, true);
        AddText(
            "Selecciona capturas consecutivas realizadas antes y después de un solo cambio. " +
            "Confirma carga de trabajo equivalente. Menor uso de recursos no demuestra mayor rendimiento.");
        var beforePicker = new ComboBox { ItemsSource = readings, DisplayMemberPath = "Date", SelectedIndex = readings.Length > 1 ? 1 : -1,
            Margin = new Thickness(0, 4, 0, 4) };
        var afterPicker = new ComboBox { ItemsSource = readings, DisplayMemberPath = "Date", SelectedIndex = readings.Length > 0 ? 0 : -1,
            Margin = new Thickness(0, 4, 0, 4) };
        var actionPicker = new ComboBox { ItemsSource = OptimizationOutcome.Actions, SelectedIndex = -1 };
        var metricPicker = new ComboBox { ItemsSource = OptimizationOutcome.Metrics, SelectedIndex = 0 };
        AddText("Antes");
        content.Children.Add(beforePicker);
        AddText("Después");
        content.Children.Add(afterPicker);
        AddText("Cambio realizado");
        content.Children.Add(actionPicker);
        AddText("Recurso evaluado");
        content.Children.Add(metricPicker);
        var comparable = new CheckBox { Content = "Confirmo una carga equivalente y un solo cambio relevante", Margin = new Thickness(0, 8, 0, 8) };
        content.Children.Add(comparable);
        AddMutationButton("Registrar resultado de optimización", () =>
        {
            if (beforePicker.SelectedItem is not PerformanceReading before || afterPicker.SelectedItem is not PerformanceReading after ||
                actionPicker.SelectedItem is not string action || metricPicker.SelectedItem is not string metric)
            {
                status.Text = "Completa la comparación.";
                return;
            }
            var current = PerformanceReview.History();
            // Records contain arrays; use persisted time identity.
            var index = Array.FindIndex(current, x => x.Date == after.Date);
            if (index < 0 || index + 1 >= current.Length || current[index + 1].Date != before.Date)
                throw new InvalidOperationException("Las capturas ya no son consecutivas; actualiza.");
            var row = OptimizationOutcome.Evaluate(action, metric, current[index + 1], current[index], comparable.IsChecked == true);
            OptimizationOutcome.Save(row);
            status.Text = row.Verdict + " · " + OptimizationOutcome.Advice(action, metric, OptimizationOutcome.History());
            Render();
        });
        var outcomes = OptimizationOutcome.History();
        content.Children.Add(MakeGrid(outcomes.Take(20).ToArray(), [("Fecha", "Date"), ("Cambio", "Action"), ("Recurso", "Metric"),
            ("Variación pp", "Change"), ("Evaluación", "Verdict")]));
        foreach (var group in outcomes.GroupBy(x => (x.Action, x.Metric)).Take(5))
            AddText(group.Key.Action + " / " + group.Key.Metric + ": " + OptimizationOutcome.Advice(group.Key.Action, group.Key.Metric, outcomes));
    }
    private void StartupWorkspace()
    {
        AddText("Inicio automático del usuario", 19, true);
        AddText("Entradas Run de tu cuenta. Impacto no medido; revisa su función antes de deshabilitar. No se detienen procesos activos.");
        var feedback = OptimizationFeedback.Read();
        var startupRows = StartupReview.Read().Select(e => new { Entry = e, e.Name, e.Command, Advice = OptimizationFeedback.Advice("Inicio",
            e.Name, feedback) }).ToArray();
        var startupGrid = MakeGrid(startupRows, [("Programa", "Name"), ("Comando", "Command"), ("Valoración previa", "Advice")]);
        content.Children.Add(startupGrid);
        AddMutationButton("Deshabilitar inicio seleccionado", () =>
        {
            var selected = startupRows.FirstOrDefault(x => ReferenceEquals(x, startupGrid.SelectedItem));
            if (selected is null)
            {
                status.Text = "Selecciona una entrada.";
                return;
            }
            var entry = selected.Entry;
            if (System.Windows.MessageBox.Show(
                this,
                $"¿Quitar {entry.Name} del inicio automático de tu cuenta? " +
                "Comprueba que no sea indispensable. Se guardará una copia para restaurarlo.",
                "Inicio automático",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            StartupReview.Disable(entry);
            Render();
        });
        var startupResults = new StackPanel();
        AddAsyncButton("Consultar tiempos de arranque registrados por Windows", async () =>
            await RunDiagnostic("Consultando registros de inicio...", async token =>
        {
            var rows = await StartupImpact.Read(token);
            startupResults.Children.Clear();
            OverviewText(
                startupResults,
                rows.Length == 0
                    ? "Sin eventos disponibles."
                    : "Eventos históricos de arranque y degradación. No se atribuye el tiempo total de arranque a un programa ni se garantiza cobertura.");
            startupResults.Children.Add(MakeGrid(rows, [("Fecha UTC", "Date"), ("Evento", "Event"), ("Componente", "Name"), ("Tiempo (ms)",
                "Milliseconds"), ("Degradación (ms)", "Degradation")]));
        }));
        content.Children.Add(startupResults);
        var backupRows = StartupReview.History().Select(b => new { Backup = b, b.Entry.Name, b.Date, b.State,
            Advice = OptimizationFeedback.Advice("Inicio", b.Entry.Name, feedback) }).ToArray();
        var backupGrid = MakeGrid(backupRows, [("Programa", "Name"), ("Fecha", "Date"), ("Estado", "State"), ("Aprendizaje", "Advice")]);
        content.Children.Add(backupGrid);
        void RateStartup(string verdict)
        {
            var row = backupRows.FirstOrDefault(x => ReferenceEquals(x, backupGrid.SelectedItem));
            if (row is null)
            {
                status.Text = "Selecciona una modificación de inicio.";
                return;
            }
            OptimizationFeedback.Set("Inicio", row.Name, verdict);
            Render();
        }
        var verdictPicker = new ComboBox { ItemsSource = new[] { "Útil", "No útil", "Reevaluar" }, SelectedIndex = -1, Width = 200,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 4) };
        System.Windows.Automation.AutomationProperties.SetName(verdictPicker, "Valoración de optimización");
        content.Children.Add(verdictPicker);
        AddMutationButton("Guardar valoración", () => { if (verdictPicker.SelectedItem is string verdict) RateStartup(verdict);
            else status.Text = "Selecciona una valoración."; });
        AddMutationButton("Restaurar inicio seleccionado", () =>
        {
            var row = backupRows.FirstOrDefault(x => ReferenceEquals(x, backupGrid.SelectedItem));
            if (row is null)
            {
                status.Text = "Selecciona una copia.";
                return;
            }
            if (System.Windows.MessageBox.Show(this, $"¿Restaurar el inicio automático de {row.Name}?", "Restaurar inicio",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            StartupReview.Restore(row.Backup);
            Render();
        });
    }
    private void HabitsWorkspace()
    {
        var state = GuardianStore.State();
        AddText("Hábitos de actividad y horarios sugeridos", 19, true);
        AddText(
            "Muestras locales de carga cada media hora a partir de consultas existentes; " +
            "no registra texto, sitios web ni contenido de ventanas. No cambia horarios automáticamente.");
        AddText(GuardianHabits.Suggest(state.Habits, DateTimeOffset.Now));
    }
    private void ProgramReviewWorkspace()
    {
        var state = GuardianStore.State();
        var currentApps = ProgramLocations.Last();
        var observedApps = currentApps is not null && (state.LastInventory is null ||
            currentApps.Date > state.LastInventory.Value) ? currentApps.Apps : state.Apps ?? [];
        AddText("Último uso observado de programas", 19, true);
        AddText("Registro local de ventanas activas cada 30 segundos fuera de Gaming/Multimedia. Sin observación no significa que un programa no se utilice.");
        var usage = state.Usage.ToDictionary(x => x.Key, x => x.LastSeen, StringComparer.OrdinalIgnoreCase);
        var kept = UsagePreferences.Read().Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var usageRows = observedApps.Select(a => new { a.Key, a.Name, LastSeen = usage.TryGetValue(a.Key,
out var last) ? last.ToLocalTime().ToString("g") : "Sin evidencia",
Review = kept.Contains(a.Key) ? "Conservar por decisión del usuario" : usage.TryGetValue(a.Key, out var seen) ? GuardianUsage.ReviewLevel(seen,
            DateTimeOffset.Now) : "No evaluable" }).ToArray();
        var usageGrid = MakeGrid(usageRows, [("Programa", "Name"), ("Último uso observado", "LastSeen"), ("Evaluación", "Review")]);
        content.Children.Add(usageGrid);
        AddMutationButton("Conservar programa seleccionado", () =>
        {
            var row = usageRows.FirstOrDefault(x => ReferenceEquals(x, usageGrid.SelectedItem));
            if (row is null)
            {
                status.Text = "Selecciona un programa.";
                return;
            }
            UsagePreferences.Set(row.Key, true);
            Render();
        });
        AddMutationButton("Volver a evaluar programa seleccionado", () =>
        {
            var row = usageRows.FirstOrDefault(x => ReferenceEquals(x, usageGrid.SelectedItem));
            if (row is null)
            {
                status.Text = "Selecciona un programa.";
                return;
            }
            UsagePreferences.Set(row.Key, false);
            Render();
        });
        AddAsyncButton("Revisar desinstalación oficial", async () =>
        {
            var row = usageRows.FirstOrDefault(x => ReferenceEquals(x, usageGrid.SelectedItem));
            if (row is null)
            {
                status.Text = "Selecciona un programa.";
                return;
            }
            var app = observedApps.Single(a => a.Key == row.Key);
            if (System.Windows.MessageBox.Show(
                this,
                $"¿Registrar los componentes observables de {app.Name} y abrir las aplicaciones instaladas de Windows? " +
                "Debes seleccionar y confirmar su desinstalación allí. Puede ser irreversible.",
                "Desinstalación oficial",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Registrando componentes previos a desinstalación...", async token =>
            {
                await Task.Run(() => UninstallReview.Begin(app, token), token);
                Render();
                status.Text = "Captura previa registrada; confirma la desinstalación en Windows.";
            }, deferDuringGaming: true);
        });
        AddText("Seguimiento de desinstalaciones", 19, true);
        var uninstallRows = UninstallReview.History().Select(r => new { Record = r, Name = r.App.Name, r.Date, r.State }).ToArray();
        var uninstallGrid = MakeGrid(uninstallRows, [("Programa", "Name"), ("Fecha", "Date"), ("Estado", "State")]);
        content.Children.Add(uninstallGrid);
        AddMutationButton("Comprobar desinstalación y carpeta restante", () =>
        {
            var row = uninstallRows.FirstOrDefault(x => ReferenceEquals(x, uninstallGrid.SelectedItem));
            if (row is null)
            {
                status.Text = "Selecciona un registro.";
                return;
            }
            var result = UninstallReview.Inspect(row.Record);
            Render();
            status.Text = result;
        });
        var residueResults = new StackPanel();
        AddAsyncButton("Buscar posibles residuos adicionales", async () =>
        {
            var row = uninstallRows.FirstOrDefault(x => ReferenceEquals(x, uninstallGrid.SelectedItem));
            if (row is null)
            {
                status.Text = "Selecciona un registro.";
                return;
            }
            await RunDiagnostic("Revisando posibles residuos sin modificar Windows...", async token =>
            {
                var candidates = await Task.Run(() => ResidueEvidence.Review(row.Record, token), token);
                residueResults.Children.Clear();
                OverviewText(residueResults, ResidueReport.Describe(candidates));
                var residueGrid = MakeGrid(candidates, [("Tipo", "Kind"), ("Ubicación", "Location"), ("Evidencia", "Evidence"),
                    ("Bytes lógicos (si medidos)", "Bytes")]);
                residueResults.Children.Add(residueGrid);
                var openResidual = new Button { Content = "Abrir carpeta residual para revisión manual", HorizontalAlignment = HorizontalAlignment.Left };
                openResidual.Click += (_, _) =>
                {
                    try
                    {
                        if (residueGrid.SelectedItem is not ResidueCandidate candidate || candidate.Kind is not ("Carpeta" or "Instalación restante"))
                        {
                            status.Text = "Selecciona una carpeta.";
                            return;
                        }
                        ConfigMiPC.Core.PreferredPaths.CheckDirectory(candidate.Location);
                        var psi = new System.Diagnostics.ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                        psi.ArgumentList.Add(candidate.Location);
                        using var process = System.Diagnostics.Process.Start(psi);
                    }
                    catch (Exception ex) { status.Text = ex.Message; }
                };
                residueResults.Children.Add(openResidual);
            }, deferDuringGaming: true);
        });
        content.Children.Add(residueResults);
        AddAsyncButton("Retirar carpeta de instalación vacía", async () =>
        {
            var row = uninstallRows.FirstOrDefault(x => ReferenceEquals(x, uninstallGrid.SelectedItem));
            if (row is null)
            {
                status.Text = "Selecciona un registro.";
                return;
            }
            if (System.Windows.MessageBox.Show(
                this,
                $"¿Retirar únicamente la carpeta vacía {row.Record.App.Location}? " +
                "No se eliminarán archivos, subcarpetas ni componentes del registro. " +
                "Se comprobará nuevamente antes de ejecutar.",
                "Retiro autorizado",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Comprobando carpeta vacía...", async token =>
            {
                await Task.Run(() => ResidueRetirement.RemoveEmptyInstallFolder(row.Record, token), token);
                Render();
                status.Text = "Carpeta vacía retirada y registrada.";
            });
        });
        AddText("Temporales residuales recuperables", 19, true);
        AddText(
            "Solo archivos .tmp/.temp antiguos en AppData local de nombre exacto o su subcarpeta directa Temp, " +
            "con identidad, fecha y SHA-256 registrados antes de desinstalar. No se garantiza propiedad exclusiva. " +
            "Se conserva copia verificada en otra unidad; no se elimina ninguna carpeta completa.");
        var recoverableGrid = MakeGrid(Array.Empty<ReviewFile>(), [("Archivo", "Path"), ("MB", "SizeMB"), ("Modificado", "ModifiedUtc")]);
        content.Children.Add(recoverableGrid);
        UninstallReviewRecord? scannedRecord = null;
        AddAsyncButton("Buscar temporales residuales recuperables", async () =>
        {
            var row = uninstallRows.FirstOrDefault(x => ReferenceEquals(x, uninstallGrid.SelectedItem));
            if (row is null)
            {
                status.Text = "Selecciona una desinstalación.";
                return;
            }
            scannedRecord = null;
            recoverableGrid.ItemsSource = Array.Empty<ReviewFile>();
            await RunDiagnostic("Revisando temporales residuales...", async token =>
            {
                recoverableGrid.ItemsSource = await Task.Run(() => ResidueRecovery.Scan(row.Record, token), token);
                scannedRecord = row.Record;
                status.Text =
                    "Solo candidatos idénticos a la captura previa; selecciona un temporal que ya no necesites. " +
                    "Revisión limitada, no demuestra exclusividad.";
            }, deferDuringGaming: true);
        });
        AddAsyncButton("Retirar temporal con copia recuperable", async () =>
        {
            if (scannedRecord is not { } record || recoverableGrid.SelectedItem is not ReviewFile file)
            {
                status.Text = "Selecciona un temporal revisado.";
                return;
            }
            if (System.Windows.MessageBox.Show(
                this,
                $"¿Copiar y retirar {file.Path}? Puede afectar datos de una aplicación. " +
                "Se conserva una copia en la unidad secundaria; no se garantizan permisos originales.",
                "Confirmar retiro recuperable",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Copiando y revalidando temporal...", async token =>
            {
                var result = await Task.Run(() => ResidueRecovery.Retire(record, file, token), token);
                status.Text = result.State;
                Render();
            }, deferDuringGaming: true);
        });
        AddButton("Consultar y recuperar copias", () => NavigateRoute(new("Recuperación", 22)));
        AddText("Historial de retiro de carpetas vacías", 19, true);
        content.Children.Add(MakeGrid(ResidueRetirement.History(), [("Fecha", "Date"), ("Programa", "Program"), ("Ruta", "Path"), ("Estado", "State")]));
        AddText("No se eliminan residuos automáticamente. La presencia de una carpeta no demuestra propiedad exclusiva.");
    }
    private void ResidueRecoveryWorkspace()
    {
        AddText("Temporales con copia recuperable", 19, true);
        var recoveryGrid = MakeGrid(ResidueRecovery.History(), [("Programa", "Program"), ("Copia", "Backup"), ("Estado", "State")]);
        content.Children.Add(recoveryGrid);
        AddAsyncButton("Recuperar temporal seleccionado", async () =>
        {
            if (recoveryGrid.SelectedItem is not ResidueCopy row)
                return;
            if (System.Windows.MessageBox.Show(this, $"¿Recuperar {row.File.Path} sin sobrescribir y conservando la copia?", "Recuperación",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Recuperando temporal...", async token => { await Task.Run(() => ResidueRecovery.Restore(row, token), token);
                status.Text = "Recuperado; copia conservada."; Render(); }, deferDuringGaming: true);
        });
    }
    private void RecommendationWorkspace()
    {
        var state = GuardianStore.State();
        var feedback = OptimizationFeedback.Read();
        AddText("Bandeja de recomendaciones (últimos 30 días; hasta 200)", 19, true);
        var policy = RuleStore.Load();
        var alerts = state.Alerts.Where(a => RecommendationPolicy.Visible(a, policy, feedback)).ToArray();
        var alertGrid = MakeGrid(alerts, [("Fecha", "Date"), ("Tipo", "Kind"), ("Recomendación", "Message"), ("Origen", "Path"),
            ("Destino propuesto", "Destination"), ("Bytes lógicos", "Bytes")]);
        content.Children.Add(alertGrid);
        var showDismissed = new CheckBox { Content = "Ver recomendaciones descartadas", Margin = new Thickness(0, 4, 0, 4) };
        content.Children.Add(showDismissed);
        showDismissed.Checked += (_, _) => alertGrid.ItemsSource = state.Alerts.Where(a => RecommendationPolicy.Dismissed(a, feedback)).ToArray();
        showDismissed.Unchecked += (_, _) => alertGrid.ItemsSource = alerts;
        var reviewAction = new ComboBox { Width = 340, MaxWidth = 500, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8) };
        System.Windows.Automation.AutomationProperties.SetName(reviewAction, "Acción para la recomendación");
        content.Children.Add(reviewAction);
        void UpdateActions()
        {
            var actions = new List<string>();
            if (alertGrid.SelectedItem is GuardianAlert a)
            {
                if (a.Kind == "Archivo" && a.Path is not null)
                {
                    actions.Add("Revisar traslado");
                    actions.Add("Recordar regla de organización");
                    actions.Add("Ignorar esta ruta");
                }
                if (a.Kind is "Almacenamiento" or "Crecimiento de C")
                    actions.Add("Revisar ocupación");
                if (a.Kind is "Cambios de almacenamiento" or "Acumulación posible")
                {
                    actions.Add("Revisar cambios de carpetas");
                    actions.Add("Abrir Seguridad de Windows");
                }
                if (a.Kind == "Programas")
                    actions.Add("Revisar ubicaciones");
                if (a.Kind == "Destino cambiado")
                    actions.Add("Verificar destinos autorizados");
                if (RecommendationPolicy.Optional(a))
                    actions.Add(RecommendationPolicy.Dismissed(a, feedback) ? "Volver a evaluar" : "Descartar recomendación");
            }
            reviewAction.ItemsSource = actions;
            reviewAction.SelectedIndex = actions.Count > 0 ? 0 : -1;
        }
        alertGrid.SelectionChanged += (_, _) => UpdateActions();
        UpdateActions();
        AddAsyncButton("Continuar con la recomendación", async () =>
        {
            if (alertGrid.SelectedItem is not GuardianAlert a || reviewAction.SelectedItem is not string action)
            {
                status.Text = "Selecciona una recomendación y una acción.";
                return;
            }
            if (action == "Revisar ocupación")
            {
                NavigateRoute(new("Almacenamiento", 4));
                return;
            }
            if (action == "Revisar cambios de carpetas")
            {
                openStorageAnomalies = true;
                NavigateRoute(new("Almacenamiento", 4));
                return;
            }
            if (action == "Abrir Seguridad de Windows")
            {
                WindowsQuery.Open("windowsdefender:");
                return;
            }
            if (action == "Revisar ubicaciones")
            {
                NavigateRoute(new("Ubicación de programas", 10));
                return;
            }
            if (action == "Verificar destinos autorizados")
            {
                openDestinationChecks = true;
                NavigateRoute(new("Ubicación de programas", 10));
                return;
            }
            if (action == "Revisar traslado" && a.Kind == "Archivo" && a.Path is not null)
            {
                migrationInput = a.Path;
                NavigateRoute(new("Traslados", 7));
                return;
            }
            if (System.Windows.MessageBox.Show(this, $"¿{action}?\\n{a.Message}\\n{a.Path ?? ""}\\nNo autoriza mover ni eliminar archivos.",
                "Confirmar preferencia", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Guardando preferencia...", token =>
            {
                token.ThrowIfCancellationRequested();
                if (!GuardianStore.State().Alerts.Contains(a))
                    throw new InvalidOperationException("La recomendación cambió; vuelve a revisar.");
                if (action is "Descartar recomendación" or "Volver a evaluar")
                    RecommendationPolicy.Set(a, action == "Descartar recomendación");
                else if (a.Kind == "Archivo" && a.Path is not null)
                {
                    if (action == "Ignorar esta ruta")
                    {
                        var p = RuleStore.ValidateScope(a.Path, false);
                        RuleStore.Change(x => x with { Exceptions = x.Exceptions!.Any(e => e.Enabled && string.Equals(e.Path, p,
                            StringComparison.OrdinalIgnoreCase))
                            ? x.Exceptions
                            : x.Exceptions.Append(
                                new PersonalException(Guid.NewGuid(), p, false, true)).ToArray()
                    });
                    }
                    else if (action == "Recordar regla de organización")
                    {
                        var r = RuleStore.NewRule(System.IO.Path.GetDirectoryName(a.Path)!, System.IO.Path.GetExtension(a.Path), Math.Max(1,
                            a.Bytes / 1048576L), 0);
                        RuleStore.Change(x => x with { Rules = x.Rules!.Any(e => e.Enabled && string.Equals(e.Folder, r.Folder,
StringComparison.OrdinalIgnoreCase) && string.Equals(e.Extension, r.Extension, StringComparison.OrdinalIgnoreCase) &&
                            e.MinimumMB == r.MinimumMB && e.MinimumAgeDays == r.MinimumAgeDays) ? x.Rules : x.Rules.Append(r).ToArray() });
                    }
                }
                status.Text = "Preferencia guardada; no se realizaron traslados ni retiros.";
                Render();
                return Task.CompletedTask;
            });
        });
        AddText(
            "Las recomendaciones son preliminares, pueden quedar obsoletas y no equivalen a espacio recuperable. " +
            "El migrador verificará las rutas y dependencias.");
        AddText(
            "Espacio cada 1 min (2 min en Gaming/OBS, sujeto a disponibilidad del coordinador); inventario cada 30 min; " +
            "revisión diaria limitada a 10 segundos con CPU, RAM y actividad de disco bajas. " +
            "Eventos de archivos independientes. Se posponen tareas durante juegos conocidos/OBS.");
        AddText(
            "Cola de hasta 2.048 cambios en carpetas elegibles; se revisan archivos estables por grupos, " +
            "además de reconciliar los 200 mayores. La cola se conserva en SQLite al actualizar el estado; " +
            "los eventos posteriores al último guardado pueden perderse ante un cierre brusco. " +
            "El destino mostrado es una carpeta propuesta; el migrador determina el nombre final.");
    }
}
