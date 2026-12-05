using System.IO;
using System.Text.Json;

using ConfigMiPC.Modules;

// RC14: pruebas del motor de optimización con un adaptador de energía simulado.
// No modifican la configuración energética real del runner ni del equipo.
internal sealed class FakePower : IPowerPlatform
{
    internal Guid Plan = PowerIds.Balanced;
    internal bool? Ac = true;
    internal Guid? Mode = PowerIds.ModeBalanced;
    internal readonly Dictionary<(Guid Plan, Guid Setting), uint> Values = new();
    internal readonly HashSet<Guid> Plans = [PowerIds.Balanced, PowerIds.HighPerformance, PowerIds.PowerSaver];
    internal int Writes;
    internal bool IgnoreModeWrites, DenyWrites;
    public Guid? ActivePlan() => Plan;
    public bool? OnAcPower() => Ac;
    public bool PlanExists(Guid plan) => Plans.Contains(plan);
    public uint? ReadAc(Guid plan, Guid subgroup, Guid setting) => Values.TryGetValue((plan, setting), out var v) ? v : null;
    public uint WriteAc(Guid plan, Guid subgroup, Guid setting, uint value)
    {
        Writes++;
        if (DenyWrites)
            return 5;
        Values[(plan, setting)] = value;
        return 0;
    }
    public uint SetActivePlan(Guid plan)
    {
        Writes++;
        if (DenyWrites)
            return 5;
        if (!Plans.Contains(plan))
            return 2;
        Plan = plan;
        return 0;
    }
    public Guid? PowerMode() => Mode;
    public uint SetPowerMode(Guid mode)
    {
        Writes++;
        if (DenyWrites)
            return 5;
        if (Mode is null)
            return 50;
        if (!IgnoreModeWrites)
            Mode = mode;
        return 0;
    }
    internal void Cpu(Guid plan, uint max, uint boost)
    {
        Values[(plan, PowerIds.ProcessorMaximum)] = max;
        Values[(plan, PowerIds.ProcessorBoost)] = boost;
    }
}

internal sealed class MemoryStore : IOptimizationStore
{
    internal readonly Dictionary<string, string> Data = new();
    internal readonly List<string> Log = [];
    internal bool FailWrites;
    public T? Read<T>(string key) => Data.TryGetValue(key, out var raw) && raw != "null" ? JsonSerializer.Deserialize<T>(raw) : default;
    public void Write<T>(string key, T value)
    {
        if (FailWrites)
            throw new IOException("disco simulado lleno");
        Data[key] = JsonSerializer.Serialize(value);
    }
    public void History(string subject, string detail) => Log.Add(subject + ": " + detail);
}

internal static class OptimizationTests
{
    internal static void Run(Action<bool, string> assert)
    {
        var now = new DateTimeOffset(2026, 12, 3, 19, 0, 0, TimeSpan.FromHours(-5));
        (FakePower power, MemoryStore store, OptimizationEngine engine) Make(OptimizationContext? ctx = null)
        {
            var p = new FakePower();
            p.Cpu(PowerIds.Balanced, 80, 0);
            p.Cpu(PowerIds.HighPerformance, 100, 2);
            p.Cpu(PowerIds.PowerSaver, 100, 1);
            var s = new MemoryStore();
            var c = ctx ?? OptimizationContext.Neutral;
            return (p, s, new OptimizationEngine(p, s, () => c, () => now));
        }
        string StateOf(OptimizationCheck[] checks, string id) => checks.First(c => c.Id == id).State;

        // 1. Sin permiso no se escribe nada y la vista previa no tiene efectos.
        {
            var (p, s, e) = Make();
            var plan = e.Plan();
            assert(StateOf(plan, OptimizationEngine.ModeCheck) == CheckState.NeedsPermission && StateOf(plan,
                OptimizationEngine.CpuMaxCheck) == CheckState.NeedsPermission, "RC14: sin autorización los ajustes quedan como «requiere permiso»");
            var run = e.Apply("Manual", CancellationToken.None);
            assert(run.Changes.Length == 0 && p.Writes == 0, "RC14: sin autorización no se modifica Windows");
            assert(e.Summary(plan).Fix == 3 && e.Summary(plan).Correct == 1, "RC14: resumen cuenta correctos y por corregir");
        }
        // 2. Categorías separadas: energía no autoriza quitar topes de CPU.
        {
            var (p, s, e) = Make();
            e.SavePolicy([OptimizationCategories.Energy], false);
            var run = e.Apply("Manual", CancellationToken.None);
            assert(p.Mode == PowerIds.ModeBestPerformance && p.Values[(PowerIds.Balanced, PowerIds.ProcessorMaximum)] == 80 &&
                p.Values[(PowerIds.Balanced, PowerIds.ProcessorBoost)] == 0, "RC14: autorizar energía no cambia topes de CPU");
            assert(run.Changes.Length == 1 && run.Changes[0].Status == ChangeStatus.Verified, "RC14: modo de energía aplicado y releído");
        }
        // 3. Varios cambios en una operación, con respaldo individual (sin el bloqueo de registro único de RC13).
        OptimizationEngine full;
        FakePower fullPower;
        MemoryStore fullStore;
        {
            var (p, s, e) = Make();
            full = e;
            fullPower = p;
            fullStore = s;
            e.SavePolicy([OptimizationCategories.Energy, OptimizationCategories.CpuLimits], true);
            var run = e.Apply("Manual", CancellationToken.None);
            assert(run.Changes.Length == 3 && run.Changes.All(c => c.Status == ChangeStatus.Verified),
                "RC14: tres ajustes aplicados y verificados en una operación");
            assert(p.Values[(PowerIds.Balanced, PowerIds.ProcessorMaximum)] == 100 && p.Values[(PowerIds.Balanced,
                PowerIds.ProcessorBoost)] == 1 && p.Mode == PowerIds.ModeBestPerformance, "RC14: valores finales correctos");
            assert(e.ActiveChanges().Length == 3 && e.ActiveChanges().All(c => c.Before != c.After), "RC14: cada ajuste conserva su valor anterior");
            int writes = p.Writes;
            var again = e.Apply("Manual", CancellationToken.None);
            assert(again.Changes.Length == 0 && p.Writes == writes && again.After.All(c => c.State is CheckState.Correct),
                "RC14: acción idempotente; ajustes correctos no se reescriben");
        }
        // 4. Restauración selectiva y protección de cambios externos.
        {
            var mode = full.ActiveChanges().First(c => c.CheckId == OptimizationEngine.ModeCheck);
            var r = full.Restore(mode.Id);
            assert(r.Status == ChangeStatus.Restored && fullPower.Mode == PowerIds.ModeBalanced && fullPower.Values[(PowerIds.Balanced,
                PowerIds.ProcessorMaximum)] == 100, "RC14: restaurar un ajuste no toca los demás");
            fullPower.Values[(PowerIds.Balanced, PowerIds.ProcessorMaximum)] = 90; // el usuario lo cambia a mano
            var max = full.ActiveChanges().First(c => c.CheckId == OptimizationEngine.CpuMaxCheck);
            var kept = full.Restore(max.Id);
            assert(kept.Status == ChangeStatus.KeptExternal && fullPower.Values[(PowerIds.Balanced, PowerIds.ProcessorMaximum)] == 90,
                "RC14: restaurar no sobrescribe un valor cambiado después por el usuario");
            // Guardian no reaplica un ajuste restaurado a mano.
            int writes = fullPower.Writes;
            full.Maintain(CancellationToken.None, TimeSpan.FromMinutes(10));
            assert(fullPower.Mode == PowerIds.ModeBalanced, "RC14: Guardian respeta un ajuste que el usuario restauró");
            assert(fullPower.Values[(PowerIds.Balanced, PowerIds.ProcessorMaximum)] == 100, "RC14: Guardian corrige un tope nuevo autorizado");
        }
        // 5. Batería, perfil de ahorro y juego aplazan; no se fuerza rendimiento.
        {
            var (p, s, e) = Make(new OptimizationContext(false, false, false, null));
            e.SavePolicy([OptimizationCategories.Energy, OptimizationCategories.CpuLimits], true);
            var run = e.Apply("Manual", CancellationToken.None);
            assert(run.Changes.Length == 0 && p.Writes == 0 && StateOf(run.After, OptimizationEngine.ModeCheck) == CheckState.Deferred,
                "RC14: con batería no se aplica la política de rendimiento");
            var (p2, s2, e2) = Make(new OptimizationContext(true, true, false, null));
            e2.SavePolicy([OptimizationCategories.Energy], false);
            assert(e2.Apply("Manual", CancellationToken.None).Changes.Length == 0 && p2.Writes == 0, "RC14: juego u OBS activo aplaza los cambios");
            var (p3, s3, e3) = Make(new OptimizationContext(true, false, true, null));
            e3.SavePolicy([OptimizationCategories.Energy], false);
            assert(e3.Apply("Manual", CancellationToken.None).Changes.Length == 0 && p3.Writes == 0, "RC14: perfil Ahorro energético se respeta");
            var (p4, s4, e4) = Make(new OptimizationContext(true, false, false, "Gaming pendiente"));
            e4.SavePolicy([OptimizationCategories.Energy], false);
            assert(e4.Apply("Manual", CancellationToken.None).Changes.Length == 0 && p4.Writes == 0,
                "RC14: restauración Gaming pendiente bloquea cambios incompatibles");
        }
        // 6. Modo no soportado, lectura que no confirma y permisos denegados.
        {
            var (p, s, e) = Make();
            p.Mode = null;
            e.SavePolicy([OptimizationCategories.Energy], false);
            assert(StateOf(e.Plan(), OptimizationEngine.ModeCheck) == CheckState.Unsupported && e.Apply("Manual",
                CancellationToken.None).Changes.Length == 0, "RC14: overlay no soportado queda como no compatible");
            var (p2, s2, e2) = Make();
            p2.IgnoreModeWrites = true;
            e2.SavePolicy([OptimizationCategories.Energy], false);
            var run = e2.Apply("Manual", CancellationToken.None);
            assert(run.Changes.Length == 1 && run.Changes[0].Status == ChangeStatus.Reverted && e2.ActiveChanges().Length == 0,
                "RC14: un ajuste que no se confirma no se muestra como corregido");
            var (p3, s3, e3) = Make();
            p3.DenyWrites = true;
            e3.SavePolicy([OptimizationCategories.CpuLimits], false);
            var denied = e3.Apply("Manual", CancellationToken.None);
            assert(denied.Changes.All(c => c.Status == ChangeStatus.Reverted && c.Detail.Contains("administrador")),
                "RC14: permiso denegado se informa sin dejar cambios");
        }
        // 7. Sin respaldo guardado no hay mutación.
        {
            var (p, s, e) = Make();
            e.SavePolicy([OptimizationCategories.Energy], false);
            s.FailWrites = true;
            bool threw = false;
            try
            {
                e.Apply("Manual", CancellationToken.None);
            }
            catch (IOException) { threw = true; }
            assert(threw && p.Writes == 0, "RC14: si el respaldo no se guarda no se modifica Windows");
        }
        // 8. Planes: Economizador vuelve a Equilibrado y luego se ajusta el modo; alto rendimiento ya es correcto.
        {
            var (p, s, e) = Make();
            p.Plan = PowerIds.PowerSaver;
            e.SavePolicy([OptimizationCategories.Energy], false);
            var run = e.Apply("Manual", CancellationToken.None);
            assert(p.Plan == PowerIds.Balanced && p.Mode == PowerIds.ModeBestPerformance && run.Changes.Length == 2,
                "RC14: Economizador → Equilibrado + Mejor rendimiento");
            var all = e.RestoreAll();
            assert(all.All(c => c.Status == ChangeStatus.Restored) && p.Plan == PowerIds.PowerSaver && p.Mode == PowerIds.ModeBalanced &&
                !e.Policy().Automatic, "RC14: restaurar todo en orden inverso");
            var (p2, s2, e2) = Make();
            p2.Plan = PowerIds.HighPerformance;
            e2.SavePolicy([OptimizationCategories.Energy, OptimizationCategories.CpuLimits], false);
            assert(e2.Plan().All(c => c.State == CheckState.Correct) && e2.Apply("Manual", CancellationToken.None).Changes.Length == 0,
                "RC14: plan de alto rendimiento sin topes ya está correcto");
            var custom = Guid.NewGuid();
            var (p3, s3, e3) = Make();
            p3.Plans.Add(custom);
            p3.Plan = custom;
            assert(StateOf(e3.Plan(), OptimizationEngine.PlanCheck) == CheckState.Info, "RC14: plan del fabricante se conserva");
        }
        // 9. Conflictos: dos reversiones externas en 24 h pausan el ajuste automático.
        {
            var (p, s, e) = Make();
            e.SavePolicy([OptimizationCategories.Energy], true);
            e.Maintain(CancellationToken.None, TimeSpan.FromMinutes(10));
            p.Mode = PowerIds.ModeBestEfficiency;
            e.Maintain(CancellationToken.None, TimeSpan.FromMinutes(10));
            assert(p.Mode == PowerIds.ModeBestPerformance, "RC14: primera reversión externa se corrige");
            p.Mode = PowerIds.ModeBestEfficiency;
            e.Maintain(CancellationToken.None, TimeSpan.FromMinutes(10));
            assert(p.Mode == PowerIds.ModeBestEfficiency && StateOf(e.Plan(), OptimizationEngine.ModeCheck) == CheckState.Conflict,
                "RC14: segunda reversión pausa el ajuste en lugar de insistir");
        }
        // 10. Migración del registro único de RC13.
        {
            var (p, s, e) = Make();
            p.Cpu(PowerIds.Balanced, 100, 0);
            s.Write(OptimizationEngine.LegacyKey, new LegacyPowerChange(PowerIds.Balanced, 85, 100, now.AddDays(-1), "maximum"));
            assert(e.MigrateLegacy() && s.Read<LegacyPowerChange>(OptimizationEngine.LegacyKey) is null &&
                e.ActiveChanges().Single().Before == "85", "RC14: recuperación de RC13 importada al diario");
            var r = e.Restore(e.ActiveChanges().Single().Id);
            assert(r.Status == ChangeStatus.Restored && p.Values[(PowerIds.Balanced, PowerIds.ProcessorMaximum)] == 85,
                "RC14: recuperación de RC13 restaurable desde RC14");
            var (p2, s2, e2) = Make();
            assert(!e2.MigrateLegacy() && e2.Journal().Length == 0, "RC14: sin registro RC13 no se crea nada");
        }
        // 11. Automática apagada: Guardian no hace nada; sin consentimiento no se puede activar.
        {
            var (p, s, e) = Make();
            assert(e.Maintain(CancellationToken.None, TimeSpan.FromMinutes(10)) is null && p.Writes == 0,
                "RC14: sin optimización automática Guardian no modifica nada");
            bool threw = false;
            try
            {
                e.SetAutomatic(true);
            }
            catch (InvalidOperationException) { threw = true; }
            assert(threw, "RC14: no se activa la automática sin categorías autorizadas");
            e.SavePolicy([OptimizationCategories.Energy], true);
            e.SetAutomatic(false);
            assert(!e.Policy().Automatic && e.Policy().HasConsent, "RC14: apagar la automática conserva permisos y ajustes");
        }
    }
}
