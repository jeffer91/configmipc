using System.IO;
using System.Text;
using System.Text.RegularExpressions;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private async Task ExportTechnicalReport()
    {
        try
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Reporte de texto (*.txt)|*.txt", DefaultExt = ".txt", AddExtension = true, FileName = $"ConfigMiPC_Diagnostico_{DateTime.Now:yyyy-MM-dd_HHmmss}.txt" };
            if (dialog.ShowDialog(this) != true)
                return;
            var session = continuous.Current();
            var report = await Task.Run(() => TechnicalReport.Build(session));
            await File.WriteAllTextAsync(dialog.FileName, report, new UTF8Encoding(true));
            status.Text = "Reporte TXT guardado correctamente.";
        }
        catch (Exception ex) { status.Text = "No se pudo guardar el reporte: " + ex.Message; }
    }
}
internal static class TechnicalReport
{
    internal static string Build(MonitorSession? session)
    {
        var b = new StringBuilder();
        void Line(string? s = "") => b.AppendLine(s ?? "Sin datos");
        void Section(string name)
        {
            Line();
            Line("=== " + name + " ===");
        }
        void Safe(string name, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex) { Line(name + ": no disponible (" + ex.GetType().Name + ")"); }
        }
        Line("CONFIGMIPC · REPORTE DE FUNCIONAMIENTO");
        Line("Generado: " + DateTimeOffset.Now.ToString("O"));
        Line("Versión: " + typeof(TechnicalReport).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false).OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion);
        Line("Alcance: datos registrados, no certificado de salud. No se ejecutaron pruebas de estrés al exportar.");
        Section("Equipo y hardware");
        foreach (var item in NativeHardware.Sections.Where(x => x.Name != "Unidades"))
            Safe(item.Name, () => { Line(item.Name); Line(item.Read()); });
        Safe("Unidades", () => { foreach (var v in VolumeService.Read()) Line($"{v.Root}: {v.FreeGB:N1}/{v.TotalGB:N1} GB libres; {v.Format}"); });
        Section("Último diagnóstico general");
        Safe("Diagnóstico", () =>
        {
            var h = ComputerHealth.Last();
            if (h is null)
            {
                Line("Sin diagnóstico guardado.");
                return;
            }
            Line("Fecha: " + h.Date.ToString("O"));
            foreach (var t in h.Tiles)
                Line($"{t.Name}: {t.Value} [{t.State}] · {t.Detail}");
            Section("Restricciones y recomendaciones");
            foreach (var f in h.Limits?.Findings ?? [])
                Line($"{f.Name}: {f.Value} [{f.State}] · {f.Detail}");
            foreach (var f in h.Findings)
                Line(f);
            Section("Procesos en la captura");
            foreach (var p in h.CpuProcesses.Concat(h.MemoryProcesses).Concat(h.IoProcesses ?? []))
                Line(p);
            Section("Sensores, dispositivos, eventos");
            foreach (var x in h.Details)
                Line(x);
        });
        Section("Monitorización prolongada");
        void Session(MonitorSession s, bool samples)
        {
            Line($"Inicio {s.Started:O} · último dato {s.Updated:O} · {s.State} · intervalo {s.Interval}s · {s.Samples} muestras · tiempo medido {s.ActiveSeconds:N1} s");
            if (s.Error is not null)
                Line(s.Error);
            foreach (var x in s.Metrics)
                Line($"{x.Name}: válidas {x.Valid}, faltantes {x.Missing}, último {x.Last:N2}, mínimo {x.Min:N2}, promedio {x.Mean:N2}, máximo {x.Max:N2}, mediana aprox. {x.Median:N2}, P95 aprox. {x.P95:N2}, muestras >=85% {x.HighSamples}, segundos >=85% {x.HighSeconds:N1}, tramo máximo {x.LongestHighSeconds:N1}, coincidencia actividad/latencia {x.LongestCorrelatedSeconds:N1}");
            Line("Unidades: latencia ms, lectura/escritura bytes/s, frecuencia MHz, VRAM MiB, carga y batería %. Mediana/P95 de porcentajes redondeadas; valores vacíos no equivalen a cero. C/D lógicos. E/S de proceso no se atribuye a un volumen.");
            foreach (var p in s.Processes)
                Line(p);
            if (samples)
            {
                Line("Últimas " + s.Recent.Length + " muestras; estadísticas anteriores abarcan toda la sesión.");
                foreach (var point in s.Recent)
                {
                    Line(point.Date.ToString("O") + " | " + string.Join(" | ", point.Values.Select(x => $"{x.Key}={x.Value?.ToString("N2") ?? "sin dato"}")));
                    if (point.Processes is { Length: > 0 })
                        foreach (var p in point.Processes)
                            Line("  Proceso (ventana previa): " + p);
                }
            }
        }
        if (session is null)
            Line("Sin sesión.");
        else
            Session(session, true);
        Section("Historial resumido");
        Safe("Sesiones", () => { foreach (var old in ContinuousMonitor.History().Where(x => x.Id != session?.Id)) Session(old, false); });
        Section("Optimización y comparación");
        Safe("Cambios", () => { foreach (var x in OptimizationOutcome.History().Take(30)) Line($"{x.Date:O} · {x.Action} · {x.Metric} · {x.Change:N1} pp · {x.Verdict}"); var p = PowerLimitReview.Pending(); if (p is not null) Line($"Recuperación disponible: {PowerLimitReview.ChangeLabel(p)} {p.Previous} → {p.Applied}"); });
        Section("Optimización inteligente (RC14)");
        Safe("Optimización", () =>
        {
            var engine = OptimizationRuntime.Default;
            var policy = engine.Policy();
            var checks = engine.Plan();
            var summary = engine.Summary(checks);
            Line($"Permisos: {(policy.HasConsent ? string.Join(", ", policy.Categories) : "ninguno")} · automática: {(policy.Automatic ? "activa" : "desactivada")} · aceptado: {policy.Accepted?.ToString("O") ?? "—"} · versión de política {policy.Version}");
            Line($"Resumen: {summary.Text} · cambios restaurables: {summary.ActiveChanges} · última ejecución: {summary.LastRun?.ToString("O") ?? "—"} · {summary.LastResult}");
            Line("Ajustes comprobados (valores con corriente):");
            foreach (var c in checks)
                Line($"  {c.Title}: ahora {c.Current} · recomendado {c.Target} · {c.State} · {c.Reason}");
            Line("Diario de cambios (más recientes primero):");
            var journal = engine.Journal();
            if (journal.Length == 0)
                Line("  Sin cambios registrados.");
            foreach (var j in journal.Take(40))
                Line($"  {j.Date:O} · {j.Title} · {j.BeforeLabel} → {j.AfterLabel} · {j.Status} · origen {j.Origin} · {j.Detail}");
            Line("Comprobar un ajuste confirma el valor en Windows; no demuestra por sí solo una mejora de rendimiento.");
        });
        Section("ConfigMiPC y Guardian");
        Safe("Guardian", () => { var g = GuardianStore.State(); var set = GuardianStore.Settings(); Line($"Habilitado: {set.Enabled}; pausado: {set.Paused}; reciente: {g.IsRecent}; CPU {g.GuardianCpuPercent:N2}%; RAM {g.GuardianWorkingSetBytes / 1048576d:N1} MB"); });
        Line("GPU NVIDIA se consulta como máximo cada 15 s cuando el controlador permite leer una sola GPU NVIDIA; las muestras entre consultas quedan vacías y no se acumula duración de carga GPU. GPU Intel y NVIDIA motor se leen mediante contadores PDH asociados por LUID DXGI, si están disponibles; temperatura CPU depende de consultas puntuales disponibles. No se miden todos los sensores, FPS ni límites físicos PL1/PL2.");
        // Eliminar rutas de perfil y nombres de usuario/equipo explícitos; no incluir inventarios de archivos o claves.
        string result = b.ToString();
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(profile))
            result = result.Replace(profile, "[PERFIL]", StringComparison.OrdinalIgnoreCase);
        foreach (var sensitive in new[] { Environment.UserName, Environment.MachineName }.Where(x => x.Length >= 3))
            result = Regex.Replace(result, @"(?<![\p{L}\p{N}])" + Regex.Escape(sensitive) + @"(?![\p{L}\p{N}])", "[OCULTO]", RegexOptions.IgnoreCase);
        return result;
    }
}
