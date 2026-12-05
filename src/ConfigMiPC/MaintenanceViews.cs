using System.Windows;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private void PreferenceBackupActions()
    {
        AddText("Preferencias locales", 19, true);
        AddText("Respalda preferencias en la unidad secundaria antes de formatear. Importar no instala programas ni reactiva Guardian.");
        AddMutationButton("Exportar preferencias a unidad secundaria", () =>
        {
            if (System.Windows.MessageBox.Show(this, "¿Guardar una copia local de tus preferencias y valoraciones?", "Respaldo",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            status.Text = PreferenceArchive.Export();
        });
        AddMutationButton("Recuperar preferencias desde archivo", () =>
        {
            var picker = new Microsoft.Win32.OpenFileDialog { Filter = "Preferencias ConfigMiPC|*.json" };
            if (picker.ShowDialog(this) != true)
                return;
            var archive = PreferenceArchive.Read(picker.FileName);
            var pending = PreferenceArchive.ValidateRules(archive.Rules).Pending;
            if (System.Windows.MessageBox.Show(
                this,
                $"¿Reemplazar preferencias locales con el respaldo del {archive.Date:g}? " +
                $"Unidad anterior: {archive.Target?.Root ?? "Sin seleccionar"}. " +
                "No se cambian rutas de Windows ni se instalan programas; Guardian quedará desactivado. " +
                $"Reglas/excepciones sin validar que quedarán deshabilitadas: {pending}. " +
                "Revísalas antes de usar el migrador.",
                "Recuperación",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            var disabled = PreferenceArchive.Import(archive);
            Render();
            status.Text = $"Preferencias recuperadas. {disabled} reglas/excepciones pendientes de revisión. Revisa unidad y activa Guardian si lo deseas.";
        });
    }
    private void BackupView()
    {
        PreferenceBackupActions();
        AddText("Inventario y reglas (formato anterior)", 19, true);
        AddText(
            "Exporta preferencias, inventario y reglas en un archivo con SHA-256. " +
            "Contiene rutas locales y datos del equipo: guárdalo de forma privada. " +
            "Otro volumen no garantiza otro disco físico; utiliza un dispositivo independiente para respaldos importantes.");
        var output = QueryBox();
        AddAsyncButton("Exportar configuración e inventario", async () =>
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { FileName = "ConfigMiPC-respaldo-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") +
                ".json", Filter = "Respaldo JSON|*.json", OverwritePrompt = true };
            if (dlg.ShowDialog(this) != true)
                return;
            await RunDiagnostic("Exportando...", async token => { await Task.Run(() => BackupService.Export(dlg.FileName, token), token);
                output.Text = "Respaldo escrito y verificado: " + dlg.FileName; });
        });
        BackupPayload? reviewed = null;
        AddAsyncButton("Inspeccionar respaldo", async () =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Respaldo JSON|*.json" };
            if (dlg.ShowDialog(this) != true)
                return;
            reviewed = null;
            await RunDiagnostic("Verificando...", async token =>
            {
                var p = await Task.Run(() => BackupService.Read(dlg.FileName), token);
                reviewed = p;
                output.Text =
                    $"Fecha: {p.Date:g}\n" +
                    $"Unidad registrada: {p.Target?.Root ?? "No configurada"}\n" +
                    $"Reglas: {p.Rules.Rules?.Length ?? 0}\n" +
                    $"Excepciones: {p.Rules.Exceptions?.Length ?? 0}\n" +
                    $"Perfil: {p.Profile.Name}\n" +
                    $"Inventario: {p.Inventory.Length}\n" +
                    "Integridad comprobada; no acredita autenticidad. No se ha aplicado ningún ajuste.";
            });
        });
        AddMutationButton("Incorporar reglas y excepciones del respaldo inspeccionado", () =>
        {
            if (reviewed is null)
            {
                status.Text = "Inspecciona primero un respaldo.";
                return;
            }
            if (System.Windows.MessageBox.Show(
                this,
                "¿Incorporar reglas y excepciones compatibles? Se conservan las actuales. " +
                "No se activará Guardian, no se cambiarán discos ni se aplicarán planes de energía.",
                "Restauración de preferencias",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            BackupService.ImportRules(reviewed);
            output.Text = "Preferencias compatibles incorporadas.";
        });
        AddText("Copia personal verificada", 19, true);
        AddAsyncButton("Respaldar archivos seleccionados", async () =>
        {
            var open = new Microsoft.Win32.OpenFileDialog { CheckFileExists = true, Multiselect = true };
            if (open.ShowDialog(this) != true)
                return;
            using var folder = new System.Windows.Forms.FolderBrowserDialog { Description = "Selecciona una carpeta existente en otro volumen" };
            if (folder.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                return;
            var files = open.FileNames;
            var dest = folder.SelectedPath;
            if (System.Windows.MessageBox.Show(this, $"¿Copiar {files.Length} archivos a {dest}? No se sobrescriben archivos. Los originales se conservan.",
                "Confirmar respaldo", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            await RunDiagnostic("Respaldando selección...", async token => { output.Text = string.Join(Environment.NewLine, await Task.Run(() =>
                BackupService.CopyMany(files, dest, token), token)); }, deferDuringGaming: true);
        });
        AddText(
            "Las copias interrumpidas pueden dejar un archivo .configmipc-partial; " +
            "no se publica como copia terminada ni se elimina automáticamente. " +
            "No es una imagen del sistema ni un respaldo recursivo de carpetas.");
    }
    private void HistoryView()
    {
        AddText(
            "Hasta 1.000 eventos recientes de Guardian, migración, limpieza, configuración y respaldos. " +
            "Los registros de recuperación no se eliminan al rotar los eventos.");
        var items = AjustesFacade.History();
        var grid = MakeGrid(items, [("Fecha", "Date"), ("Tipo", "Kind"), ("Elemento", "Subject"), ("Estado", "State"), ("Detalle", "Detail")]);
        content.Children.Add(grid);
        var filter = RuleInput("Filtrar por tipo, elemento o estado");
        AddButton("Aplicar filtro", () => grid.ItemsSource = items.Where(x =>
            ($"{x.Kind} {x.Subject} {x.State} {x.Detail}").Contains(filter.Text, StringComparison.OrdinalIgnoreCase)).ToArray());
        AddButton("Actualizar historial", Render);
    }
    private void SettingsRecoveryView()
    {
        AddText("Restauración de carpetas personales y variables de caché", 19, true);
        var grid = MakeGrid(LocalHistory.Changes(), [("Fecha", "Date"), ("Ajuste", "Subject"), ("Anterior", "Old"), ("Nuevo", "New"), ("Estado", "State")]);
        content.Children.Add(grid);
        AddMutationButton("Restaurar ajuste seleccionado", () =>
        {
            if (grid.SelectedItem is not SettingChange change)
            {
                status.Text = "Selecciona un ajuste.";
                return;
            }
            if (System.Windows.MessageBox.Show(
                this,
                $"¿Restaurar {change.Subject} a {change.Old ?? "(sin valor)"}? " +
                "Solo si el estado actual coincide con el registrado.",
                "Confirmar",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            SettingsRecovery.Restore(change);
            Render();
            status.Text = "Ajuste restaurado y comprobado.";
        });
        AddButton("Ir a perfiles para restaurar energía", () => menu.SelectedIndex = 15);
        AddText(
            "La recuperación de rutas que conservaron archivos no mueve ni borra datos. " +
            "Los registros antiguos exigen carpetas vacías y volumen identificado; " +
            "sin identidad se requiere recuperación manual. No se reconstruyen archivos eliminados por limpieza.");
    }
    private void UpdateView()
    {
        AddText(
            "Consulta el paquete portable publicado para el commit actual de main. " +
            "Consulta también al iniciar y cada seis horas; solo instala con autorización.");
        var output = QueryBox();
        ReleaseCheck? release = null;
        AddAsyncButton("Buscar actualización", async () =>
        {
            release = null;
            await RunDiagnostic("Consultando GitHub...", async token =>
            {
                if (checkingUpdate)
                    throw new InvalidOperationException("Hay una comprobación de actualización en curso. Reintenta al terminar.");
                checkingUpdate = true;
                updateNotice.Content = "Comprobando versión…";
                try
                {
                    release = await UpdateService.Check(token);
                    ShowUpdateStatus(release);
                }
                catch { ShowUpdateFailure(); throw; }
                finally { checkingUpdate = false; }
                output.Text = release is null ? "El commit actual de main aún no tiene un paquete publicado." : $"Versión publicada: {release.Tag}\n" +
(release.Different ? "El commit publicado es distinto del instalado." : "El commit publicado coincide con el instalado.") +
                    $"\nPaquete verificable: {release.AssetName}";
            });
        });
        SettingsLink("Abrir publicaciones oficiales", "https://github.com/jeffer91/configmipc/releases");
        AddAsyncButton("Actualizar y reiniciar", async () => { if (release is null ||
            !release.Different) { status.Text = "Consulta primero una publicación distinta."; return; } await InstallUpdate(release); });
        AddButton("Abrir publicación exacta de main", () => { if (release is null) { status.Text = "Consulta primero la publicación."; return;
            } WindowsQuery.Open(release.Page); });
        AddAsyncButton("Verificar ZIP descargado", async () =>
        {
            if (release is null)
            {
                status.Text = "Consulta primero la publicación.";
                return;
            }
            var checkedRelease = release;
            var open = new Microsoft.Win32.OpenFileDialog { Filter = "Paquete portable|*.zip" };
            if (open.ShowDialog(this) != true)
                return;
            await RunDiagnostic("Verificando SHA-256...", async token => { await Task.Run(() => UpdateService.Verify(open.FileName,
                checkedRelease, token), token); output.Text = "El tamaño y SHA-256 coinciden con GitHub. No se ha ejecutado el archivo."; });
        });
        AddText(
            "La coincidencia de hash no sustituye una firma digital del editor. " +
            "La actualización portable comprueba el paquete, espera el cierre y prueba la interfaz antes de sustituir el ejecutable. " +
            "Conserva una copia anterior. Desactiva Guardian antes de actualizar. " +
            "Para instalaciones administradas por Git usa Iniciar.cmd.");
    }
    private void SettingsView()
    {
        AddText("Preferencias locales", 19, true);
        AddButton("Respaldar o recuperar preferencias", () => NavigateRoute(new("Respaldos", 20)));
        AddText("Retiros de archivos: " + (SafetyGate.RetirementEnabled ? "Habilitados para esta sesión" : "Bloqueados por seguridad"));
        AddButton(SafetyGate.RetirementEnabled ? "Bloquear retiros" : "Habilitar retiros para pruebas de esta sesión", () =>
        {
            if (SafetyGate.RetirementEnabled)
                SafetyGate.RetirementEnabled = false;
            else if (System.Windows.MessageBox.Show(this,
                "Versión candidata. Habilita solo tras respaldar datos y para probar con archivos desechables. " +
                "Los retiros siguen requiriendo autorización individual y son permanentes. ¿Continuar?",
                "Seguridad",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No) == MessageBoxResult.Yes)
                SafetyGate.RetirementEnabled = true;
            Render();
        });
        var target = PreferenceStore.Load();
        var rules = RuleStore.Load();
        var profile = ProfileService.Load();
        var guardian = GuardianStore.Settings();
        AddText(
            $"Unidad preferida: {target?.Root ?? "Sin seleccionar"} · Nivel: {rules.Level} · Perfil: {profile.Name}\n" +
            $"Guardian: {(guardian.Enabled ? "Habilitado" : "Desactivado")} · Inicio con Windows: {(guardian.StartWithWindows ? "Sí" : "No")}");
        AddText(
            "Usa el selector superior de Ajustes para configurar Guardian, reglas, unidad, respaldos y actualizaciones. " +
            "Los perfiles de energía están en Gaming.");
        AddText(
            "Configuraciones y registros en el perfil local de Windows. " +
            "No se envían archivos personales a servicios externos. " +
            "La consulta de actualizaciones y WinGet requieren internet.");
    }
}
