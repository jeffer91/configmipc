using System.IO;
using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private sealed class PackageItem
    {
        internal ProgramEntry Entry;
        internal CheckBox Pick = new();
        internal TextBlock State = new() { TextWrapping = TextWrapping.Wrap };
        internal DockPanel Panel = new() { Margin = new Thickness(0, 2, 0, 2) };
        internal string Code = "unknown";
        internal PackageItem(ProgramEntry entry)
        {
            Entry = entry;
        }
    }
    private void AddProgramInstaller()
    {
        AddText("Asistente de programas", 22, true);
        var rows = new List<PackageItem>();
        var list = new StackPanel();
        PackageItem[] wizardRows = [];
        int page = 0;
        bool advancedMode = false;
        var summary = new TextBlock { Margin = new Thickness(0, 6, 0, 8), TextWrapping = TextWrapping.Wrap };
        var filter = new TextBox { MinWidth = 220, Margin = new Thickness(0, 4, 0, 6) };
        var mode = new ComboBox { ItemsSource = new[] { "Todos", "Pendientes", "Instalados", "Actualizaciones", "Revisar", "Guiados / web" },
            SelectedIndex = 0, Margin = new Thickness(0, 4, 0, 6) };
        var details = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 180, MinHeight = 55,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var silentMode = new CheckBox { Content = "Instalación silenciosa en paquetes compatibles (mantiene permisos y licencias)",
            IsChecked = true, Margin = new Thickness(0, 4, 0, 4) };
        var secondaryTemp = new CheckBox { Content = "Usar unidad secundaria para temporales de instaladores WinGet",
            IsChecked = InstallerTemporary.Available(), Margin = new Thickness(0, 4, 0, 4) };
        var storeState = new TextBlock { Text = "Microsoft Store: destino sin comprobar", TextWrapping = TextWrapping.Wrap };
        var saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            saved = LocalDatabase.Default.Read<Dictionary<string, string>>("program-results") ?? saved;
        }
        catch { }
        string Key(ProgramEntry e) => PackageCenter.Key(e.Source, e.Id!);
        void Refresh()
        {
            summary.Text =
                $"{rows.Count(r => r.Pick.IsChecked == true)} seleccionados · " +
                $"{rows.Count(r => r.Code is "installed" or "upgrade")} instalados · " +
                $"{rows.Count(r => r.Code == "missing")} pendientes · " +
                $"{rows.Count(r => r.Code == "upgrade")} actualizables · " +
                $"{rows.Count(r => r.Code is "unknown" or "error")} por comprobar";
            foreach (var r in rows)
            {
                if (!advancedMode)
                {
                    r.Panel.Visibility = wizardRows.Skip(page * 5).Take(5).Contains(r) ? Visibility.Visible : Visibility.Collapsed;
                    continue;
                }
                var match = string.IsNullOrWhiteSpace(filter.Text) || (r.Entry.Name + " " + r.Entry.Id + " " + r.Entry.Category + " " +
                    r.Entry.Method).Contains(filter.Text.Trim(), StringComparison.OrdinalIgnoreCase);
                bool visible = mode.SelectedIndex switch
                {
                    1 => r.Code == "missing",
                    2 => r.Code is "installed" or "upgrade",
                    3 => r.Code == "upgrade",
                    4 => r.Code is "unknown" or "error",
                    5 => r.Entry.Id is null,
                    _ => true
                };
                r.Panel.Visibility = match && visible ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        void AddRow(ProgramEntry e)
        {
            if (e.Id is not null && rows.Any(r => r.Entry.Id is not null && Key(r.Entry) == Key(e)))
                return;
            var r = new PackageItem(e);
            r.Pick.Content = e.Name + " · " + e.Method;
            r.Pick.MinWidth = 300;
            r.Pick.Margin = new Thickness(0, 0, 12, 0);
            r.Pick.IsEnabled = e.Id is not null;
            r.Code = e.Id is null ? "guided" : "unknown";
            r.State.Text = e.Id is null ? "Abrir sitio oficial; no automatizado" : saved.TryGetValue(Key(e), out var old) ? "Anterior: " +
                old : "Sin comprobar";
            DockPanel.SetDock(r.Pick, Dock.Left);
            r.Panel.Children.Add(r.Pick);
            if (e.Id is null)
            {
                var b = new Button { Content = "Abrir", Margin = new Thickness(0, 0, 8, 0) };
                b.Click += (_, _) => { try { ProgramService.OpenOfficial(e); } catch (Exception ex) { status.Text = ex.Message; } };
                DockPanel.SetDock(b, Dock.Left);
                r.Panel.Children.Add(b);
            }
            r.Panel.Children.Add(r.State);
            list.Children.Add(r.Panel);
            rows.Add(r);
            r.Pick.Checked += (_, _) => Refresh();
            r.Pick.Unchecked += (_, _) => Refresh();
        }
        void Set(PackageItem r, string code, string label)
        {
            r.Code = code;
            r.State.Text = label;
            r.State.Foreground = Brush(code is "installed" ? "#16754B" : code is "error" ? "#B42318" : "#986000");
            if (r.Entry.Id is not null)
                saved[Key(r.Entry)] = label;
            Refresh();
        }
        void Save()
        {
            LocalDatabase.Default.Write("program-results", saved);
        }
        bool Consent() => System.Windows.MessageBox.Show(this,
            "¿Autorizar consultas a los catálogos WinGet y Microsoft Store? " +
                "Se aceptan los términos de las fuentes para consultar paquetes; " +
                "no se aceptan licencias de aplicaciones automáticamente.",
            "Fuentes de programas",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;
        foreach (var e in ProgramService.Catalog)
            AddRow(e);
        try
        {
            foreach (var e in LocalDatabase.Default.Read<ProgramEntry[]>("extra-programs-v2") ?? [])
                if (e.Id is not null)
                    AddRow(e);
            foreach (var id in LocalDatabase.Default.Read<string[]>("extra-programs") ?? [])
                AddRow(new(id, ProgramService.ValidateId(id), "https://github.com/microsoft/winget-pkgs", "WinGet"));
        }
        catch { }
        wizardRows = rows.ToArray();
        var remembered = (LocalDatabase.Default.Read<string[]>("wizard-selected") ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var r in wizardRows.Where(r => r.Entry.Id is not null))
            r.Pick.IsChecked = remembered.Contains(Key(r.Entry));
        async Task Scan(CancellationToken token)
        {
            foreach (var r in rows.Where(r => r.Entry.Id is not null))
                Set(r, "unknown", "Sin comprobar en esta consulta");
            int done = 0;
            foreach (var source in new[] { "winget", "msstore" })
            {
                ReportProgress(done, 4, "Consultando instalados · " + source);
                var installed = await PackageCenter.List(source, false, token);
                ReportProgress(++done, 4, "Consultando actualizaciones · " + source);
                var upgrades = await PackageCenter.List(source, true, token);
                ReportProgress(++done, 4, source);
                var ins = PackageCenter.Parse(installed, source);
                var ups = PackageCenter.Parse(upgrades, source);
                details.Text = source + "\n" + installed + "\nActualizaciones:\n" + upgrades;
                foreach (var item in ins.Concat(ups).DistinctBy(x => PackageCenter.Key(x.Source, x.Id)))
                    AddRow(new(item.Name, item.Id, "https://" + (source == "msstore" ? "apps.microsoft.com/detail/" +
                        item.Id : "github.com/microsoft/winget-pkgs"), source == "msstore" ? "Microsoft Store" : "WinGet", source, "Detectados"));
                var map = ins.Select(x => PackageCenter.Key(x.Source, x.Id)).ToHashSet();
                var updates = ups.Select(x => PackageCenter.Key(x.Source, x.Id)).ToHashSet();
                foreach (var r in rows.Where(r => r.Entry.Id is not null && r.Entry.Source == source))
                {
                    var key = Key(r.Entry);
                    if (updates.Contains(key))
                        Set(r, "upgrade", "Actualización disponible");
                    else if (map.Contains(key))
                        Set(r, "installed", PackageCenter.Success(upgrades) ||
                            PackageCenter.Absent(upgrades) ? "Instalado · sin actualización detectada" : "Instalado · actualización sin comprobar");
                    else if (PackageCenter.Success(installed) || PackageCenter.Absent(installed))
                        Set(r, "missing", "No localizado · comprobar antes de instalar");
                    else
                        Set(r, "unknown", "Consulta de fuente no completada");
                }
                Save();
            }
            Refresh();
        }
        async Task<bool> RunQueue(bool upgrade, bool all, PackageItem[]? scope = null)
        {
            if (!Consent())
                return false;
            var chosen = (scope ?? rows.ToArray()).Where(r => r.Entry.Id is not null && (all || r.Pick.IsChecked == true) && (!upgrade ||
                r.Code == "upgrade")).ToArray();
            var useSilent = silentMode.IsChecked == true;
            var useSecondaryTemp = secondaryTemp.IsChecked == true;
            if (chosen.Length == 0)
            {
                status.Text = "Selecciona programas.";
                return false;
            }
            if (System.Windows.MessageBox.Show(
                this,
                (upgrade
                    ? "¿Solo actualizar aplicaciones ya instaladas con actualización disponible? No se instalarán ausentes."
                    : "¿Instalar únicamente los programas que falten? No se actualizarán los existentes.") +
                (useSecondaryTemp
                    ? "\nTEMP/TMP se redirigirán al volumen secundario para WinGet; " +
                      "los instaladores pueden ignorarlo. Si no se valida el destino, se detiene la cola."
                    : "\nLos temporales conservan las rutas habituales.") +
                "\nLos instaladores pueden pedir permisos, licencias y utilizar C. " +
                "Los fallos aislados se registran; la cola se pausa ante problemas generales o reinicios.\n" +
                string.Join(
                    "\n",
                    chosen.Where(r => !upgrade || r.Code == "upgrade")
                        .Select(r => r.Entry.Name + " · " + r.Entry.Source)),
                "Confirmar cola",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return false;
            bool completed = false;
            await RunDiagnostic(upgrade ? "Actualizando programas..." : "Instalando pendientes...", async token =>
            {
                var remaining = chosen.Select(r => Key(r.Entry)).ToList();
                void Checkpoint() => LocalDatabase.Default.Write(upgrade ? "upgrade-remaining" : "install-remaining", remaining.ToArray());
                void Finished(PackageItem r)
                {
                    remaining.Remove(Key(r.Entry));
                    Save();
                    Checkpoint();
                }
                Checkpoint();
                if (await UpdateActivityGate.Reason(token) is string initialReason)
                    throw new IOException("Cola aplazada: " + initialReason + " Selección conservada.");
                bool storeReady = true;
                if (!upgrade && chosen.Any(r => r.Entry.Source == "msstore"))
                {
                    try
                    {
                        var root = Path.GetPathRoot(Environment.SystemDirectory)!;
                        var actual = await PackageCenter.StoreVolume(token);
                        storeState.Text = "Microsoft Store: " + actual;
                        storeReady = string.Equals(Path.GetPathRoot(actual), root, StringComparison.OrdinalIgnoreCase);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { storeReady = false; storeState.Text = "Microsoft Store: " + ex.Message; }
                }
                var updateKeys = new HashSet<string>();
                if (upgrade)
                {
                    foreach (var src in chosen.Select(r => r.Entry.Source).Distinct())
                    {
                        var raw = await PackageCenter.List(src, true, token);
                        if (!PackageCenter.Success(raw) && !PackageCenter.Absent(raw))
                            throw new IOException("No se pudieron comprobar actualizaciones de " + src);
                        foreach (var item in PackageCenter.Parse(raw, src))
                            updateKeys.Add(PackageCenter.Key(item.Source, item.Id));
                    }
                }
                int done = 0;
                foreach (var r in chosen)
                {
                    token.ThrowIfCancellationRequested();
                    var e = r.Entry;
                    if (GamingSession.KnownGameOrRecordingRunning())
                    {
                        Set(r, upgrade ? "upgrade" : "unknown", "Aplazado por juego conocido u OBS.");
                        Save();
                        break;
                    }
                    ReportProgress(done, chosen.Length, "Comprobando " + e.Name);
                    Set(r, "unknown", "Comprobando instalación existente...");
                    try
                    {
                        if (upgrade && !updateKeys.Contains(Key(e)))
                        {
                            Set(r, "unknown", "Omitido: sin actualización confirmada");
                            Finished(r);
                            ReportProgress(++done, chosen.Length, e.Name);
                            continue;
                        }
                        var before = PackageCenter.Detect(await PackageCenter.Exact(e, token), e);
                        if (before == ProgramService.Presence.Unknown)
                        {
                            Set(r, "unknown", "Omitido: instalación no confirmada");
                            Finished(r);
                            ReportProgress(++done, chosen.Length, e.Name);
                            continue;
                        }
                        if (upgrade && before != ProgramService.Presence.Installed)
                        {
                            Set(r, "missing", "Omitido: no instalado");
                            Finished(r);
                            ReportProgress(++done, chosen.Length, e.Name);
                            continue;
                        }
                        if (!upgrade && before == ProgramService.Presence.Installed)
                        {
                            Set(r, "installed", "Instalado · omitido");
                            Finished(r);
                            ReportProgress(++done, chosen.Length, e.Name);
                            continue;
                        }
                        ReportProgress(done, chosen.Length, "Validando paquete " + e.Name);
                        var ficha = await PackageCenter.Show(e, token);
                        if (!PackageCenter.Success(ficha))
                        {
                            Set(r, "error", "Paquete no disponible en la fuente");
                            Finished(r);
                            ReportProgress(++done, chosen.Length, e.Name);
                            continue;
                        }
                        if (!upgrade && e.Source == "msstore")
                        {
                            if (!storeReady)
                            {
                                Set(r, "error", "Omitido: configura y verifica destino Store antes de instalar");
                                Finished(r);
                                ReportProgress(++done, chosen.Length, e.Name);
                                continue;
                            }
                            var actual = await PackageCenter.StoreVolume(token);
                            if (!string.Equals(Path.GetPathRoot(actual), Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase))
                                throw new IOException("Cambió el volumen Store.");
                        }
                        if (await UpdateActivityGate.Reason(token) is string reason)
                        {
                            Set(r, upgrade ? "upgrade" : "unknown", "Aplazado: " + reason);
                            Save();
                            break;
                        }
                        Set(r, "unknown", upgrade ? "Actualizando..." : "Descargando / instalando; atiende permisos si aparecen");
                        ReportProgress(done, chosen.Length, (upgrade ? "Actualizando " : "Instalando ") + e.Name);
                        var result = await PackageCenter.Execute(e, upgrade, !upgrade &&
                            e.Source == "winget" ? ProgramService.ProposedFolder(e.Id!) : null, useSilent, useSecondaryTemp);
                        details.Text = e.Name + "\n" + result.Description + "\nRegistro: " + result.Log + "\nRegistros WinGet: " +
                            PackageCenter.WingetLogFolder;
                        LocalHistory.Add("Programas", Key(e), result.Description + " | " + result.Log);
                        if (result.Code != 0)
                        {
                            Set(r, "error", "Error: " + result.Description);
                            Save();
                            token.ThrowIfCancellationRequested();
                            var action = PackageCenter.ActionFor(result.Code);
                            if (action == PackageCenter.FailureAction.Ask)
                            {
                                if (System.Windows.MessageBox.Show(this, e.Name + ": " + result.Description +
"\n¿Omitir este paquete y continuar con los siguientes? No se reintentará automáticamente.", "Instalación cancelada", MessageBoxButton.YesNo,
                                    MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                                    break;
                            }
                            else if (action == PackageCenter.FailureAction.Stop)
                                break;
                            Finished(r);
                            ReportProgress(++done, chosen.Length, e.Name);
                            continue;
                        }
                        token.ThrowIfCancellationRequested();
                        ReportProgress(done, chosen.Length, "Verificando " + e.Name);
                        var after = PackageCenter.Detect(await PackageCenter.Exact(e, token), e);
                        if (after != ProgramService.Presence.Installed)
                        {
                            Set(r, "error", "Resultado no confirmado");
                            Save();
                            break;
                        }
                        if (upgrade)
                        {
                            var raw = await PackageCenter.List(e.Source, true, token);
                            if (!PackageCenter.Success(raw) && !PackageCenter.Absent(raw))
                            {
                                Set(r, "unknown", "Actualización ejecutada; verificación pendiente");
                                Save();
                                break;
                            }
                            if (PackageCenter.Parse(raw, e.Source).Any(x => PackageCenter.Key(x.Source, x.Id) == Key(e)))
                            {
                                Set(r, "upgrade", "Sigue disponible una actualización");
                                Save();
                                Finished(r);
                                ReportProgress(++done, chosen.Length, e.Name);
                                continue;
                            }
                        }
                        var location = await Task.Run(() => PackageCenter.Location(e, token), token);
                        Set(r, "installed", (upgrade ? "Actualizado" : "Instalado") + " · " + location);
                        LocalHistory.Add("Programas", Key(e), r.State.Text);
                        Save();
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { Set(r, "error", "Error: " + ex.Message); Save(); break; }
                    Finished(r);
                    ReportProgress(++done, chosen.Length, e.Name);
                }
                Save();
                Checkpoint();
                var errors = chosen.Count(r => r.Code == "error");
                if (remaining.Count > 0 || errors > 0)
                    throw new IOException($"Cola con {errors} incidencias y {remaining.Count} pendientes de reanudar. Revisa el resumen y los registros.");
                completed = chosen.All(r => r.Code == "installed");
            });
            return completed;
        }
        var pageLabel = new TextBlock { FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 8) };
        var report = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        var wizardButtons = new StackPanel();
        var wizardSwitch = new CheckBox { Content = "Mostrar centro avanzado de programas", Margin = new Thickness(0, 8, 0, 8) };
        var advancedPanel = new StackPanel();
        var choices = new Dictionary<PackageItem, string>();
        int pages = (wizardRows.Length + 4) / 5;
        var catalogKey = WizardProgress.CatalogKey(wizardRows.Select(r => r.Entry.Id is null ? "manual:" + r.Entry.Name + ":" + r.Entry.Source : Key(r.Entry)));
        page = WizardProgress.Resume(LocalDatabase.Default.Read<WizardCheckpoint>("wizard-progress"), catalogKey, pages);
        PackageItem[] Group() => wizardRows.Skip(page * 5).Take(5).ToArray();
        void ShowPage()
        {
            bool end = page >= pages;
            pageLabel.Text = end ? "Resumen del asistente" : $"Grupo {page + 1} de {pages} · elige hasta cinco programas";
            wizardButtons.Visibility = end ? Visibility.Collapsed : Visibility.Visible;
            report.Visibility = end ? Visibility.Visible : Visibility.Collapsed;
            if (end)
                    report.Text = string.Join(
                        Environment.NewLine,
                        wizardRows.Select(r =>
                            r.Entry.Name + ": " +
                            (choices.TryGetValue(r, out var label)
                                ? label
                                : r.Entry.Id is null
                                    ? "Manual/web; sin verificar"
                                    : remembered.Contains(Key(r.Entry))
                                        ? "Selección guardada"
                                        : "Sin selección guardada") +
                            " · " + r.State.Text));
            Refresh();
        }
        async Task SaveAndAdvance()
        {
            var next = remembered.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var r in Group().Where(r => r.Entry.Id is not null))
            {
                if (r.Pick.IsChecked == true)
                    next.Add(Key(r.Entry));
                else
                    next.Remove(Key(r.Entry));
            }
            bool stored = false;
            await RunDiagnostic("Guardando avance del asistente...", token =>
            {
                token.ThrowIfCancellationRequested();
                WizardProgress.Save(catalogKey, page + 1, next);
                stored = true;
                return Task.CompletedTask;
            });
            if (!stored)
                return;
            foreach (var r in Group())
                choices[r] = r.Entry.Id is null
                    ? "Acceso web o instalación manual; sin verificar"
                    : r.Pick.IsChecked == true
                        ? "Seleccionado"
                        : "Omitido por el usuario";
            remembered = next;
            page++;
            ShowPage();
        }
        void WizardAsync(string label, Func<Task> action)
        {
            var b = new Button { Content = label, Margin = new Thickness(0, 4, 0, 4), HorizontalAlignment = HorizontalAlignment.Left };
            b.Click += async (_, _) => { if (OperationActive) return; wizardButtons.IsEnabled = false; wizardSwitch.IsEnabled = false;
list.IsEnabled = false; try { await action(); } catch (Exception ex) { status.Text = ex.Message; } finally { wizardButtons.IsEnabled = true;
                wizardSwitch.IsEnabled = true; list.IsEnabled = true; } };
            wizardButtons.Children.Add(b);
        }
        AddText(
            "Marca los programas que quieres instalar. Los accesos web y manuales se abren desde su sitio oficial. " +
            "Ningún programa se instala sin confirmación.");
        content.Children.Add(secondaryTemp);
        AddText(
            "Temporales: se crea una carpeta privada por instalación WinGet. No se alteran TEMP/TMP de Windows " +
            "ni se borran archivos automáticamente. Microsoft Store y los instaladores que no respetan el entorno pueden seguir usando C.");
        content.Children.Add(wizardSwitch);
        content.Children.Add(pageLabel);
        content.Children.Add(list);
        content.Children.Add(wizardButtons);
        content.Children.Add(report);
        WizardAsync("Continuar con este grupo", async () =>
        {
            if (Group().Any(r => r.Pick.IsChecked == true && r.Entry.Id is not null))
            {
                if (await RunQueue(false, false, Group()))
                    await SaveAndAdvance();
            }
            else if (System.Windows.MessageBox.Show(this, "¿Continuar sin instalar programas de este grupo?", "Confirmar",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                await SaveAndAdvance();
        });
        var extras = new Expander { Header = "Otras opciones de este grupo", Margin = new Thickness(0, 6, 0, 8) };
        var extraActions = new StackPanel { Margin = new Thickness(8) };
        void Extra(string label, Func<Task> action)
        {
            var button = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 3) };
            button.Click += async (_, _) => { if (OperationActive) return; wizardButtons.IsEnabled = false; extras.IsEnabled = false;
list.IsEnabled = false; try { await action(); } catch (Exception ex) { status.Text = ex.Message; } finally { wizardButtons.IsEnabled = true;
                extras.IsEnabled = true; list.IsEnabled = true; } };
            extraActions.Children.Add(button);
        }
        Extra("Comprobar programas del grupo", async () =>
        {
            if (page >= pages || !Consent())
                return;
            await RunDiagnostic("Comprobando grupo...", async token =>
            {
                foreach (var r in Group().Where(r => r.Entry.Id is not null))
                {
                    var presence = PackageCenter.Detect(await PackageCenter.Exact(r.Entry, token), r.Entry);
                    Set(r, presence == ProgramService.Presence.Installed ? "installed" : presence == ProgramService.Presence.Missing ? "missing" : "unknown",
                        presence == ProgramService.Presence.Installed
                            ? "Instalado"
                            : presence == ProgramService.Presence.Missing
                                ? "No localizado"
                                : "Sin confirmación");
                }
                Save();
            }, deferDuringGaming: true);
        });
        Extra("Guardar selección sin instalar", async () =>
        {
            if (page < pages && System.Windows.MessageBox.Show(this, "¿Guardar la selección y continuar sin instalar?", "Confirmar",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                await SaveAndAdvance();
        });
        Extra("Volver al grupo anterior", async () =>
        {
            if (page <= 0 || advancedMode)
                return;
            bool stored = false;
            await RunDiagnostic("Guardando posición...", token => { token.ThrowIfCancellationRequested(); WizardProgress.Save(catalogKey,
                page - 1, remembered); stored = true; return Task.CompletedTask; });
            if (stored)
            {
                page--;
                ShowPage();
            }
        });
        Extra("Volver al primer grupo", async () =>
        {
            if (advancedMode)
                return;
            bool stored = false;
            await RunDiagnostic("Guardando posición...", token => { token.ThrowIfCancellationRequested(); WizardProgress.Save(catalogKey, 0,
                remembered); stored = true; return Task.CompletedTask; });
            if (stored)
            {
                page = 0;
                ShowPage();
            }
        });
        extras.Content = extraActions;
        content.Children.Add(extras);
        int advancedStart = content.Children.Count;
        AddText(
            "Las actualizaciones se limitan a los paquetes confirmados y autorizados. " +
            "Se aplazan si se detectan juegos conocidos, OBS, batería baja o carga elevada; la selección se conserva.");
        AddText(
            "Destino: programas tradicionales en el destino nativo del instalador (preferencia C:); " +
            "paquetes Store en el volumen administrado por Windows.");
        content.Children.Add(storeState);
        AddAsyncButton("Comprobar volumen Microsoft Store", async () => await RunDiagnostic("Consultando volumen Store...", async t =>
            storeState.Text = "Microsoft Store: " + await PackageCenter.StoreVolume(t)));
        AddAsyncButton("Configurar Store en unidad de Windows", async () =>
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory)!;
            if (System.Windows.MessageBox.Show(this, "¿Cambiar el volumen predeterminado de paquetes para todo Windows a " + root +
"? No se trasladan aplicaciones existentes. Puede requerir permisos o registrar el volumen desde Configuración.", "Confirmar",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Configurando volumen Store...", async t =>
            {
                var actual = await PackageCenter.StoreVolume(t, root);
                storeState.Text = "Microsoft Store: " + actual;
                if (!string.Equals(Path.GetPathRoot(actual), root, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("No se confirmó la unidad preferida.");
            });
        });
        AddButton("Abrir configuración de almacenamiento (verificar unidad de Windows)", () =>
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:savelocations") { UseShellExecute = true }));
        AddButton("Abrir biblioteca de Microsoft Store / actualizaciones", () =>
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-windows-store://downloadsandupdates") { UseShellExecute = true }));
        AddText("Buscar en catálogo / filtrar estado", 17, true);
        content.Children.Add(filter);
        content.Children.Add(mode);
        filter.TextChanged += (_, _) => Refresh();
        mode.SelectionChanged += (_, _) => Refresh();
        AddAsyncButton("Detectar instalados, pendientes y actualizaciones", async () =>
            { if (Consent()) await RunDiagnostic("Inventario de programas...", Scan); });
        void Select(Func<PackageItem, bool> pred)
        {
            foreach (var r in rows)
                r.Pick.IsChecked = r.Entry.Id is not null && pred(r);
        }
        var controls = new WrapPanel();
        void Small(string label, Action action)
        {
            var b = new Button { Content = label, Margin = new Thickness(0, 3, 6, 3), Padding = new Thickness(9, 5, 9, 5) };
            b.Click += (_, _) => action();
            controls.Children.Add(b);
        }
        Small("Seleccionar todo", () => Select(_ => true));
        Small("Deseleccionar", () => Select(_ => false));
        Small("Solo pendientes", () => Select(r => r.Code == "missing"));
        Small("Solo actualizables", () => Select(r => r.Code == "upgrade"));
        Small("Visibles", () => Select(r => r.Panel.Visibility == Visibility.Visible));
        content.Children.Add(controls);
        content.Children.Add(silentMode);
        AddAsyncButton("Instalar seleccionados (solo faltantes)", () => RunQueue(false, false));
        AddAsyncButton("Instalar todo el catálogo compatible", () => RunQueue(false, true));
        AddAsyncButton("Solo actualizar seleccionados", () => RunQueue(true, false));
        AddAsyncButton("Solo actualizar todos los detectados", async () =>
        {
            if (!Consent())
                return;
            bool scanned = false;
            await RunDiagnostic("Detectando actualizaciones...", async t => { await Scan(t); t.ThrowIfCancellationRequested(); scanned = true; });
            if (scanned)
                await RunQueue(true, true);
        });
        AddButton("Seleccionar incidencias para reintentar", () => Select(r => r.Entry.Id is not null && (r.Code == "error" ||
            (saved.TryGetValue(Key(r.Entry), out var v) && v.StartsWith("Error:")))));
        AddButton("Recuperar selección de instalación pendiente", () =>
{ var pending = LocalDatabase.Default.Read<string[]>("install-remaining") ?? []; Select(r => r.Entry.Id is not null &&
            pending.Contains(Key(r.Entry))); });
        AddButton("Recuperar selección de actualización pendiente", () =>
{ var pending = LocalDatabase.Default.Read<string[]>("upgrade-remaining") ?? []; Select(r => r.Entry.Id is not null &&
            pending.Contains(Key(r.Entry))); });
        AddButton("Abrir registros de ConfigMiPC", () => { Directory.CreateDirectory(PackageCenter.LogFolder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(PackageCenter.LogFolder) { UseShellExecute = true }); });
        AddButton("Abrir registros nativos de WinGet", () =>
{ if (!Directory.Exists(PackageCenter.WingetLogFolder)) throw new IOException("No hay registros en la ruta predeterminada. Consulta winget --info.");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(PackageCenter.WingetLogFolder) { UseShellExecute = true }); });
        AddText("Para cancelar, utiliza el control de operación de la barra inferior; el instalador activo termina normalmente.");
        content.Children.Add(summary);
        AddText("Buscar nuevos programas en WinGet y Microsoft Store", 19, true);
        var query = RuleInput("Nombre del programa");
        var sourcePicker = new ComboBox { ItemsSource = new[] { "winget", "msstore" }, SelectedIndex = 0 };
        content.Children.Add(sourcePicker);
        var found = MakeGrid(Array.Empty<PackageRow>(), [("Programa", "Name"), ("ID", "Id"), ("Origen", "Source"), ("Versión", "Version")]);
        content.Children.Add(found);
        AddAsyncButton("Buscar en la fuente seleccionada", async () =>
        {
            if (!Consent())
                return;
            await RunDiagnostic("Buscando paquetes...", async t => { var src = (string)sourcePicker.SelectedItem;
                var raw = await PackageCenter.Search(query.Text, src, t); details.Text = raw; found.ItemsSource = PackageCenter.Parse(raw, src); });
        });
        AddAsyncButton("Revisar ficha y añadir resultado seleccionado", async () =>
        {
            if (found.SelectedItem is not PackageRow item)
            {
                status.Text = "Selecciona un resultado.";
                return;
            }
            if (!Consent())
                return;
            var entry = new ProgramEntry(item.Name, item.Id, item.Source == "msstore" ? "https://apps.microsoft.com/detail/" +
                item.Id : "https://github.com/microsoft/winget-pkgs", item.Source == "msstore" ? "Microsoft Store" : "WinGet", item.Source, "Añadidos");
            await RunDiagnostic("Comprobando ficha...", async t =>
            {
                var raw = await PackageCenter.Show(entry, t);
                details.Text = raw;
                if (!PackageCenter.Success(raw))
                    throw new IOException("Ficha no disponible.");
                if (System.Windows.MessageBox.Show(this, raw + "\n¿Añadir este paquete al catálogo?", "Confirmar editor y fuente",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return;
                var extra = (LocalDatabase.Default.Read<ProgramEntry[]>("extra-programs-v2") ?? []).Append(entry).DistinctBy(e => Key(e)).Take(200).ToArray();
                LocalDatabase.Default.Write("extra-programs-v2", extra);
                AddRow(entry);
                Refresh();
            });
        });
        var advanced = new Expander { Header = "Detalles de consultas y diagnóstico", Content = details, Margin = new Thickness(0, 8, 0, 8) };
        content.Children.Add(advanced);
        AddText(
            "Los servicios web y juegos guiados no se cuentan como instalaciones automáticas. " +
            "Las ubicaciones declaradas no prueban todos los componentes. " +
            "Microsoft Store gestiona sus actualizaciones según sus preferencias.");
        while (content.Children.Count > advancedStart)
        {
            var child = content.Children[advancedStart];
            content.Children.RemoveAt(advancedStart);
            advancedPanel.Children.Add(child);
        }
        content.Children.Add(advancedPanel);
        advancedPanel.Visibility = Visibility.Collapsed;
        wizardSwitch.Checked += (_, _) => { if (diagnostic is not null) { wizardSwitch.IsChecked = false; return; } advancedMode = true;
extras.Visibility = Visibility.Collapsed; advancedPanel.Visibility = Visibility.Visible; pageLabel.Visibility = Visibility.Collapsed;
            wizardButtons.Visibility = Visibility.Collapsed; report.Visibility = Visibility.Collapsed; Refresh(); };
        wizardSwitch.Unchecked += (_, _) => { advancedMode = false; extras.Visibility = Visibility.Visible;
            advancedPanel.Visibility = Visibility.Collapsed; pageLabel.Visibility = Visibility.Visible; ShowPage(); };
        ShowPage();
    }
}
