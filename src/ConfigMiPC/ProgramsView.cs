using System.IO;
using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private void ProgramsView()
    {
        AddText("Revisa qué está en el disco del sistema y prepara destinos compatibles en la unidad preferida. No se ejecutan instaladores.");
        var system = Path.GetPathRoot(Environment.SystemDirectory)!;
        string? target = null;
        try
        {
            target = PreferredPaths.Target().Root;
        }
        catch { }
        var destination = target;
        if (destination is null)
            AddButton("Seleccionar unidad secundaria", () => NavigateRoute(new("Configuración inicial", 3)));
        var summary = new TextBox { IsReadOnly = true, BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent,
            TextWrapping = TextWrapping.Wrap };
        content.Children.Add(summary);
        var grid = MakeGrid(Array.Empty<ProgramLocationRow>(), [("Programa", "Name"), ("Versión", "Version"), ("Unidad", "Unit"), ("Estado",
            "Status"), ("Ruta observada", "Location")]);
        grid.MaxHeight = 380;
        content.Children.Add(grid);
        var detail = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 55 };
        content.Children.Add(detail);
        ProgramLocationRow[] rows = [];
        var filter = new TextBox { Margin = new Thickness(0, 4, 0, 4) };
        AddText("Buscar programa o ubicación");
        content.Children.Add(filter);
        void ApplyFilter() => grid.ItemsSource = rows.Where(r => (r.Name + " " + r.Location + " " + r.Status).Contains(filter.Text,
            StringComparison.OrdinalIgnoreCase)).ToArray();
        filter.TextChanged += (_, _) => ApplyFilter();
        void Show(ProgramLocationSnapshot? snap)
        {
            rows = (snap?.Apps ?? []).Select(a => ProgramLocations.Describe(a, system, destination)).OrderByDescending(r =>
                r.Status == "Revisar C" || r.Status == "Ubicación mixta").ThenBy(r => r.Name).ToArray();
            summary.Text = snap is null
                ? "Sin inventario. Analiza para comenzar."
                : $"{rows.Length} entradas de desinstalación · " +
                  $"{rows.Count(r => r.Status == "Revisar C")} en C/sistema para revisar · " +
                  $"{rows.Count(r => r.Status == "En unidad preferida")} en destino · " +
                  $"{rows.Count(r => r.Status == "Sin verificar" || r.Status == "Ubicación mixta")} por confirmar · " +
                  $"{snap.Date:g}";
            ApplyFilter();
        }
        grid.SelectionChanged += (_, _) =>
        {
            if (grid.SelectedItem is not ProgramLocationRow row)
            {
                detail.Text = "Selecciona un programa.";
                return;
            }
            var remembered = OptimizationFeedback.Read().Any(x => x.Category == "Ubicación de programa" &&
                x.Subject == ProgramLocations.PreferenceKey(row) && x.Verdict == "Útil");
            detail.Text = row.Location + Environment.NewLine + row.Evidence + Environment.NewLine + row.Advice +
                (remembered ? Environment.NewLine + "Ubicación revisada y aceptada por el usuario." : "");
        };
        AddAsyncButton("Analizar ubicación de programas", async () => await RunDiagnostic("Consultando inventario de Windows...", async token =>
            Show(await ProgramasFacade.CaptureLocations(token)), deferDuringGaming: true));
        AddAsyncButton("Medir carpeta declarada del programa seleccionado", async () =>
        {
            if (grid.SelectedItem is not ProgramLocationRow row)
            {
                status.Text = "Selecciona un programa.";
                return;
            }
            var path = ProgramLocations.LocalPath(row.App.Location);
            if (path is null || !string.Equals(Path.GetPathRoot(path), system, StringComparison.OrdinalIgnoreCase) || string.Equals(path, system,
                StringComparison.OrdinalIgnoreCase) || !Directory.Exists(path))
            {
                status.Text = "No hay carpeta de instalación declarada y existente en el disco del sistema. Revisa datos asociados desde Archivos.";
                return;
            }
            await RunDiagnostic("Midiendo carpeta declarada...", async token =>
            {
                var captured = await Task.Run(() => FolderGrowthReview.Capture(path, token, GamingSession.KnownGameOrRecordingRunning), token);
                var previous = FolderGrowthReview.Previous(captured);
                var measured = FolderGrowthReview.Rows(captured, previous);
                detail.Text = $"{row.Name} · {captured.Date:g} · {captured.Items.Sum(x => x.Bytes) / 1073741824d:N3} GiB lógicos observados, " +
(captured.Partial || captured.Items.Any(x => x.Partial) ? "medición parcial" : "alcance revisado") +
". No prueba espacio recuperable ni incluye todos los datos asociados." + Environment.NewLine + string.Join(Environment.NewLine,
measured.Take(5).Select(x => $"{x.Path}: {x.GiB:N3} GiB · {x.Change}")) + Environment.NewLine +
                    "Consulta el detalle en Archivos / Almacenamiento (elige la misma carpeta).";
            }, deferDuringGaming: true);
        });
        AddButton("Revisar datos y cachés en el disco del sistema", () => NavigateRoute(new("Almacenamiento", 4)));
        AddButton("Abrir aplicaciones instaladas de Windows", () => WindowsQuery.Open("ms-settings:appsfeatures"));
        AddButton("Abrir destinos de contenido nuevo", () => WindowsQuery.Open("ms-settings:savelocations"));
        AddMutationButton("Preparar carpetas de programas y juegos en unidad preferida", () =>
        {
            var v = PreferredPaths.Target();
            if (MessageBox.Show(this, "¿Crear Programas y Juegos en " + v.Root + "? No cambia instalaciones ni mueve archivos.",
                "Preparar destino", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            foreach (var name in new[] { "Programas", "Juegos" })
                PreferredPaths.EnsureSafeDirectory(Path.Combine(v.Root, name), v);
            LocalHistory.Add("Ubicaciones", v.Root, "Carpetas Programas y Juegos preparadas; no hay traslados.");
            status.Text = "Destinos preparados. Selección de rutas desde cada aplicación o instalador oficial.";
        });
        AddMutationButton("Recordar ubicación seleccionada como aceptada", () =>
        {
            if (grid.SelectedItem is not ProgramLocationRow row)
            {
                status.Text = "Selecciona un programa.";
                return;
            }
            if (MessageBox.Show(this, "¿Recordar esta ubicación para " + row.Name + "? No autoriza cambios en archivos.", "Preferencia",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            OptimizationFeedback.Set("Ubicación de programa", ProgramLocations.PreferenceKey(row), "Útil");
            status.Text = "Ubicación aceptada para esta versión y ruta.";
        });
        AddText(
            "El registro puede omitir aplicaciones portables, Store, componentes y rutas. " +
            "Una ruta declarada no prueba que todos los archivos estén allí. " +
            "No se mueven programas ni se cambian rutas globales de Windows.");
        Show(ProgramLocations.Last());
        var verificationPanel = new Expander { Header = "Verificación de destinos autorizados", IsExpanded = false, Margin = new Thickness(0, 8, 0, 0) };
        var verificationContent = new StackPanel();
        verificationPanel.Content = verificationContent;
        content.Children.Add(verificationPanel);
        bool verificationBuilt = false;
        verificationPanel.Expanded += (_, _) =>
        {
            if (verificationBuilt)
                return;
            verificationBuilt = true;
            int start = content.Children.Count;
            try
            {
                DestinationVerificationWorkspace();
            }
            catch (Exception ex) { renderError = ex.Message; AddText("No se pudo comprobar: " + ex.Message); }
            finally { while (content.Children.Count > start) { var child = content.Children[start]; content.Children.RemoveAt(start);
                verificationContent.Children.Add(child); } }
        };
        if (openDestinationChecks)
        {
            openDestinationChecks = false;
            verificationPanel.IsExpanded = true;
        }
        var guidePanel = new Expander { Header = "Destinos de aplicaciones y juegos", IsExpanded = false, Margin = new Thickness(0, 8, 0, 0) };
        var panel = new StackPanel();
        guidePanel.Content = panel;
        content.Children.Add(guidePanel);
        bool built = false;
        guidePanel.Expanded += (_, _) =>
        {
            if (built)
                return;
            built = true;
            int start = content.Children.Count;
            try
            {
                ApplicationDestinationWorkspace();
            }
            catch (Exception ex) { renderError = ex.Message; AddText("No se pudieron consultar destinos: " + ex.Message); }
            finally { while (content.Children.Count > start) { var child = content.Children[start]; content.Children.RemoveAt(start);
                panel.Children.Add(child); } }
        };
    }
    private void ApplicationDestinationWorkspace()
    {
        AddText(
            "Prepara destinos compatibles. No instala ni traslada programas. " +
            "Para cualquier aplicación sin guía, utiliza su configuración o instalador oficial " +
            "y comprueba el destino real.");
        var grid = MakeGrid(ApplicationDestinations.Read(), [("Aplicación", "Name"), ("Método", "Mode"), ("Destino propuesto", "Path"),
            ("Estado", "State"), ("Verificación", "Observation")]);
        grid.MaxHeight = 260;
        content.Children.Add(grid);
        var detail = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 65 };
        content.Children.Add(detail);
        void Refresh()
        {
            var id = (grid.SelectedItem as DestinationRow)?.Guide.Id;
            var rows = ApplicationDestinations.Read();
            grid.ItemsSource = rows;
            grid.SelectedItem = rows.FirstOrDefault(r => r.Guide.Id == id);
        }
        grid.SelectionChanged += (_, _) =>
        {
            detail.Text = grid.SelectedItem is DestinationRow r ? $"{r.Guide.Method}: {r.Path}" + Environment.NewLine + r.Guide.Instructions +
                Environment.NewLine + "Comprobar: " + r.Guide.Verify : "Selecciona una guía.";
        };
        AddMutationButton("Preparar destino seleccionado", () =>
        {
            if (grid.SelectedItem is not DestinationRow r)
            {
                status.Text = "Selecciona una guía.";
                return;
            }
            if (MessageBox.Show(this, $"¿Preparar {r.Path}? No cambia la aplicación ni mueve datos.", "Autorizar preparación",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            ApplicationDestinations.Prepare(r.Guide.Id, r.Path, false);
            Refresh();
            status.Text = "Carpeta preparada; aplica el ajuste en la aplicación.";
        });
        AddMutationButton("Configurar caché compatible seleccionada", () =>
        {
            if (grid.SelectedItem is not DestinationRow r || r.Guide.Tool.Length == 0)
            {
                status.Text = "Selecciona una guía con variable compatible. Los demás destinos se configuran en cada aplicación.";
                return;
            }
            if (GamingSession.KnownGameOrRecordingRunning())
            {
                status.Text = "Aplazado durante juego o grabación.";
                return;
            }
            if (MessageBox.Show(
                this,
                $"¿Configurar la variable de usuario para {r.Name} en {r.Path}? " +
                "Cierra antes las herramientas de desarrollo y comprueba que el destino sea privado. " +
                "No se mueven datos anteriores.",
                "Autorizar caché",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            ApplicationDestinations.Prepare(r.Guide.Id, r.Path, true);
            Refresh();
            status.Text = "Variable verificada; abre una nueva terminal y comprueba el uso real.";
        });
        AddButton("Abrir instrucciones oficiales seleccionadas", () =>
        {
            if (grid.SelectedItem is DestinationRow r)
                WindowsQuery.Open(r.Guide.Source);
        });
        AddMutationButton("Registrar destino comprobado por el usuario", () =>
        {
            if (grid.SelectedItem is not DestinationRow r)
            {
                status.Text = "Selecciona una guía.";
                return;
            }
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Selecciona el destino real comprobado dentro de la unidad preferida" };
            if (dialog.ShowDialog(this) != true)
                return;
            if (MessageBox.Show(
                this,
                "¿Has comprobado personalmente que la aplicación utiliza esta carpeta y funciona? " +
                "Se registrará tu declaración, no una verificación automática.",
                "Confirmar comprobación",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            ApplicationDestinations.RecordObservation(r.Guide.Id, dialog.FolderName);
            Refresh();
            status.Text = "Comprobación declarada guardada.";
        });
        AddButton("Configurar contenido nuevo de Windows", () => WindowsQuery.Open("ms-settings:savelocations"));
        AddButton("Configurar descargas y carpetas personales", () => NavigateRoute(new("Descargas", 11)));
        AddText(
            "Para Brave, Telegram, WhatsApp, PokeMMO y otros programas sin adaptador validado, " +
            "revisa sus opciones de almacenamiento. No se cambian perfiles, claves internas, " +
            "AppData ni ProgramData de forma global.");
    }
    private void DownloadsView()
    {
        AddText("Almacenamiento personal", 22, true);
        AddText(
            "Configura todas las carpetas pendientes con un clic. Conserva los archivos anteriores. " +
            "Cierra navegadores y aplicaciones que usen estas carpetas antes de cambiar rutas.");
        try
        {
            _ = PreferredPaths.Target();
        }
        catch (Exception ex) { AddText("Primero configura la unidad preferida: " + ex.Message); return; }
        var summary = new System.Windows.Controls.TextBlock { TextWrapping = System.Windows.TextWrapping.Wrap,
            Margin = new System.Windows.Thickness(0, 8, 0, 8) };
        var grid = MakeGrid(Array.Empty<DownloadService.RouteResult>(), [("Carpeta", "Folder"), ("Ruta", "Path"), ("Estado", "State")]);
        void ShowRoutes()
        {
            var rows = DownloadService.Routes.Select(r =>
            {
                try
                {
                    var path = DownloadService.Current(r.Name);
                    var same = string.Equals(path, DownloadService.Destination(r.Name), StringComparison.OrdinalIgnoreCase);
                    return new DownloadService.RouteResult(r.Label, path, same ? "Ruta configurada; falta prueba" : "Pendiente", false);
                }
                catch (Exception ex) { return new DownloadService.RouteResult(r.Label, "", ex.Message, false); }
            }).ToArray();
            grid.ItemsSource = rows;
            summary.Text = "Revisa las seis rutas y ejecuta la prueba.";
        }
        async Task Execute(bool redirect)
        {
            if (redirect && System.Windows.MessageBox.Show(this,
"¿Guardar desde ahora tus carpetas personales en el otro disco? Los archivos que ya tienes no se mueven con este paso.", "Confirmar",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic(redirect ? "Configurando carpetas..." : "Verificando carpetas...", async token =>
            {
                folderRoutesVerified = false;
                var progress = new Progress<(int Done, int Total, string Stage)>(p =>
                    { if (!token.IsCancellationRequested) ReportProgress(p.Done, p.Total, p.Stage); });
                var rows = await Task.Run(() => DownloadService.ProcessAll(redirect, token, progress), token);
                grid.ItemsSource = rows;
                folderRoutesVerified = rows.Length == 6 && rows.All(r => r.Verified);
                summary.Text = $"{rows.Count(r => r.Verified)}/6 carpetas verificadas mediante escritura y lectura. " +
                    (folderRoutesVerified ? "Puedes continuar." : "Revisa las incidencias.");
            });
        }
        AddAsyncButton("Guardar siempre en el otro disco", () => Execute(true));
        AddAsyncButton("Comprobar las carpetas", () => Execute(false));
        content.Children.Add(summary);
        content.Children.Add(grid);
        ShowRoutes();
        AddButton("Continuar al siguiente paso", () => menu.SelectedIndex = 0);
        AddText("Archivos que siguen en C", 17, true);
        AddText("Se mueven solo los archivos sueltos de cada carpeta. Las subcarpetas no se tocan, para no romper proyectos ni programas.");
        foreach (var route in DownloadService.Routes)
        {
            var legacy = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), route.Name);
            if (!System.IO.Directory.Exists(legacy))
                continue;
            AddAsyncButton("Mover archivos de " + route.Label, async () =>
            {
                var files = await Task.Run(() => MigrationService.LooseFiles(legacy));
                if (files.Length == 0)
                    status.Text = "No hay archivos sueltos que mover en " + route.Label + ".";
                else
                    await MoveFiles(files);
            });
            AddButton("Abrir la carpeta anterior de " + route.Label, () =>
System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe") { UseShellExecute = true,
                    Arguments = string.Concat((char)34, legacy, (char)34) }));
        }
        AddText("Prueba adicional: descarga un archivo desde tu navegador y confirma su destino. Las aplicaciones pueden usar rutas propias.");
    }
    private void CacheView()
    {
        AddText(
            "Cachés y temporales · configura solo las herramientas que utilizas. " +
            "No se trasladan ni borran datos existentes. Cierra las herramientas antes de cambiar variables.");
        var tools = new ComboBox { ItemsSource = CacheService.Tools, SelectedIndex = 0, MinWidth = 200, HorizontalAlignment = HorizontalAlignment.Left };
        content.Children.Add(tools);
        var info = new TextBox { IsReadOnly = true, BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) };
        content.Children.Add(info);
        void ShowSetting()
        {
            if (tools.SelectedItem is not string tool)
                return;
            string destination;
            try
            {
                destination = CacheService.Destination(tool);
            }
            catch { destination = "Selecciona unidad preferida"; }
            info.Text = CacheService.Variable(tool) + " · Actual (usuario): " + (CacheService.Current(tool) ?? "No configurado") +
                Environment.NewLine + "Destino: " + destination + Environment.NewLine + "Comprueba en terminal nueva: " + CacheService.VerifyCommand(tool);
            if (tool == "nuget-scratch")
                info.Text += Environment.NewLine +
                    "Cierra todos los procesos NuGet, dotnet y Visual Studio antes de cambiar; " +
                    "deben usar el mismo directorio temporal de coordinación.";
            if (tool == "uv")
                info.Text += Environment.NewLine + "Puede reducir rendimiento si los entornos Python están en otro volumen.";
        }
        tools.SelectionChanged += (_, _) => ShowSetting();
        ShowSetting();
        AddAsyncButton("Configurar destino seleccionado", async () =>
        {
            if (tools.SelectedItem is not string tool)
                return;
            var dest = CacheService.Destination(tool);
            var warning = tool == "nuget-scratch"
                ? " Cierra todos los procesos NuGet/dotnet/Visual Studio " +
                  "antes de continuar."
                : " Cierra las herramientas relacionadas.";
            if (MessageBox.Show(this, $"¿Configurar {CacheService.Variable(tool)} en {dest}?" + warning +
" Comprueba que la carpeta no es compartida con usuarios no autorizados. Se conserva el contenido anterior.", "Autorizar cambio",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Configurando destino...", async token =>
            {
                await Task.Run(() => { token.ThrowIfCancellationRequested(); CacheService.Configure(tool, dest); }, token);
                ShowSetting();
                status.Text = "Variable de usuario verificada; confirma uso real en terminal nueva.";
            }, deferDuringGaming: true);
        });
        var cacheGrid = MakeGrid(Array.Empty<CacheSample>(), [("Aplicación / alcance", "Application"), ("Ruta", "Path"), ("MiB lógicos", "MB"),
            ("Archivos", "Files"), ("Parcial", "Partial")]);
        cacheGrid.MaxHeight = 300;
        content.Children.Add(cacheGrid);
        AddAsyncButton("Medir cachés y temporales conocidos", async () => await RunDiagnostic("Midiendo metadatos...", async token =>
            cacheGrid.ItemsSource = await Task.Run(() => CacheInventory.Read(token), token), deferDuringGaming: true));
        AddButton("Revisar temporales elegibles para limpieza", () => NavigateRoute(new("Limpieza", 13)));
        AddButton("Revisar residuos tras desinstalación", () => NavigateRoute(new("Uso, desinstalación y residuos", 5, "programs")));
        AddButton("Revisar otros datos por carpeta", () => NavigateRoute(new("Almacenamiento", 4)));
        AddButton("Abrir almacenamiento de Windows", () => WindowsQuery.Open("ms-settings:storagesense"));
        AddButton("Restaurar configuración anterior", () => NavigateRoute(new("Recuperación", 22)));
        AddText(
            "La medición es acotada, puede ser parcial y no demuestra espacio recuperable. " +
            "Para temporales de instalaciones WinGet, activa la opción en Programas / Instalar y actualizar. " +
            "No se cambia TEMP/TMP global, AppData, ProgramData, paquetes globales de NuGet " +
            "ni temporales de Windows. La configuración por proyecto, proceso o aplicación puede prevalecer.");
    }
}
