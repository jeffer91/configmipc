using System.IO;
namespace ConfigMiPC.Modules;

// RC14 · Motor de optimización inteligente.
// Ciclo: detectar → evaluar → autorizar → respaldar → aplicar → verificar → registrar → mantener/restaurar.
// Solo actúa sobre categorías autorizadas por el usuario y sobre valores que puede releer.
// No modifica BIOS, voltajes, límites eléctricos, estado mínimo de CPU ni configuración con batería.

internal static class OptimizationCategories
{
    internal const string Energy = "energia";
    internal const string CpuLimits = "topes-cpu";
    internal static readonly OptimizationCategory[] All = [
        new(Energy,"Energía con corriente",
            "Con el cargador conectado pone el modo de energía de Windows en «Mejor rendimiento» y, si el plan es Economizador, vuelve a Equilibrado.",
            "Más respuesta y frecuencia cuando hace falta; algo más de temperatura, ruido y consumo con corriente. La batería no cambia."),
        new(CpuLimits,"Quitar topes de CPU",
            "Con corriente lleva el máximo del procesador a 100 % si estaba limitado (1–99 %) y habilita el Turbo si estaba deshabilitado.",
            "Estos topes a veces se ponen a propósito para bajar la temperatura. Si tu equipo se calienta mucho, no actives esta categoría."),
    ];
}
internal sealed record OptimizationCategory(string Id, string Title, string Does, string Effect);

internal static class CheckState
{
    internal const string Correct = "Correcto";
    internal const string Fix = "Por corregir";
    internal const string Info = "Se conserva";
    internal const string Unsupported = "No compatible";
    internal const string NoData = "Sin datos";
    internal const string NeedsPermission = "Requiere permiso";
    internal const string Deferred = "Aplazado";
    internal const string Conflict = "Conflicto externo";
}

internal static class ChangeStatus
{
    internal const string Backed = "Respaldado";          // registro guardado antes de escribir; resultado incierto si quedó así
    internal const string Verified = "Verificado";
    internal const string NotVerified = "No verificado";
    internal const string Reverted = "Revertido";          // no se confirmó y se devolvió el valor anterior
    internal const string Restored = "Restaurado";
    internal const string KeptExternal = "Conservado (cambio externo)";
    internal static bool IsActive(string status) => status is Verified or NotVerified or Backed;
}

internal sealed record OptimizationPolicy(int Version, string[] Categories, bool Automatic, DateTimeOffset? Accepted)
{
    internal const int CurrentVersion = 1;
    internal static OptimizationPolicy None { get; } = new(CurrentVersion, [], false, null);
    internal bool Allows(string category) => Version == CurrentVersion && Categories.Contains(category);
    internal bool HasConsent => Version == CurrentVersion && Accepted is not null && Categories.Length > 0;
}

internal sealed record OptimizationContext(bool? OnAc, bool GameOrRecording, bool SavingProfile, string? OtherPending)
{
    internal static OptimizationContext Neutral { get; } = new(true, false, false, null);
}

internal sealed record OptimizationCheck(string Id, string Category, string Title, string Current, string Target, string State, string Reason,
    Guid Plan, string? Before = null, string? After = null);

internal sealed record OptimizationChange(Guid Id, string CheckId, string Category, string Title, Guid Plan, string Before, string After,
    DateTimeOffset Date, string Status, string Origin, string Detail, string BeforeLabel, string AfterLabel);

internal sealed record ConflictInfo(int Count, DateTimeOffset First, DateTimeOffset? PausedUntil);

internal sealed record OptimizationState(DateTimeOffset? LastRun, string LastResult, DateTimeOffset? NextReview, Dictionary<string,
    ConflictInfo> Conflicts, string[]? UserRestored = null)
{
    internal static OptimizationState Empty => new(null, "Sin ejecuciones", null, new(), []);
}

internal sealed record OptimizationSummary(int Correct, int Fix, int NoData, int Waiting, int ActiveChanges, bool Automatic, bool Consent,
    string LastResult, DateTimeOffset? LastRun, DateTimeOffset? NextReview)
{
    internal string Text => $"{Correct} correctos · {Fix} por corregir · {NoData} sin datos" + (Waiting > 0 ? $" · {Waiting} en espera" : "");
}

internal sealed record OptimizationRun(OptimizationChange[] Changes, OptimizationCheck[] After, string Message);

internal interface IOptimizationStore
{
    T? Read<T>(string key);
    void Write<T>(string key, T value);
    void History(string subject, string detail);
}

internal sealed class OptimizationEngine
{
    internal const string PolicyKey = "optimization-policy";
    internal const string JournalKey = "optimization-journal";
    internal const string StateKey = "optimization-state";
    internal const string LegacyKey = "processor-limit-recovery";
    internal const string PlanCheck = "plan", ModeCheck = "modo", CpuMaxCheck = "cpu-max", CpuBoostCheck = "cpu-turbo";
    private const int JournalLimit = 200;
    internal static readonly TimeSpan ConflictPause = TimeSpan.FromHours(24);

    private readonly IPowerPlatform power;
    private readonly IOptimizationStore store;
    private readonly Func<OptimizationContext> context;
    private readonly Func<DateTimeOffset> clock;
    private static readonly object Sync = new();

    internal OptimizationEngine(IPowerPlatform power, IOptimizationStore store, Func<OptimizationContext> context, Func<DateTimeOffset>? clock = null)
    {
        this.power = power;
        this.store = store;
        this.context = context;
        this.clock = clock ?? (() => DateTimeOffset.Now);
    }

    // ───────────── Persistencia ─────────────
    internal OptimizationPolicy Policy() => store.Read<OptimizationPolicy>(PolicyKey) is { } p &&
        p.Version == OptimizationPolicy.CurrentVersion ? p : OptimizationPolicy.None;
    internal void SavePolicy(string[] categories, bool automatic)
    {
        var valid = categories.Where(c => OptimizationCategories.All.Any(x => x.Id == c)).Distinct().ToArray();
        var policy = new OptimizationPolicy(OptimizationPolicy.CurrentVersion, valid, automatic && valid.Length > 0, valid.Length > 0 ? clock() : null);
        store.Write(PolicyKey, policy);
        store.History(
            "Permisos de optimización",
            valid.Length == 0
                ? "Sin categorías autorizadas"
                : $"Categorías: {string.Join(", ", valid.Select(Title))} · automática: {(policy.Automatic ? "sí" : "no")}");
    }
    internal void SetAutomatic(bool automatic)
    {
        var p = Policy();
        if (automatic && !p.HasConsent)
            throw new InvalidOperationException("Primero elige qué categorías puede corregir ConfigMiPC.");
        store.Write(PolicyKey, p with
        {
            Automatic = automatic
        });
        store.History(
            "Optimización automática",
            automatic
                ? "Activada; los ajustes autorizados se mantendrán."
                : "Desactivada; los ajustes aplicados se conservan hasta que los restaures.");
    }
    internal OptimizationChange[] Journal() => store.Read<OptimizationChange[]>(JournalKey) ?? [];
    internal OptimizationChange[] ActiveChanges() => Journal().Where(c => ChangeStatus.IsActive(c.Status)).ToArray();
    internal OptimizationState State()
    {
        var s = store.Read<OptimizationState>(StateKey) ?? OptimizationState.Empty;
        if (s.Conflicts is null)
            s = s with
            {
                Conflicts = new()
            };
        if (s.UserRestored is null)
            s = s with
            {
                UserRestored = []
            };
        return s;
    }
    private void SaveJournal(IEnumerable<OptimizationChange> items) => store.Write(JournalKey, items.OrderByDescending(x =>
        x.Date).Take(JournalLimit).ToArray());
    private void Upsert(OptimizationChange change)
    {
        var list = Journal().Where(x => x.Id != change.Id).Prepend(change);
        SaveJournal(list);
        // Confirmar que el respaldo quedó guardado antes de seguir.
        if (!Journal().Any(x => x.Id == change.Id && x.Status == change.Status))
            throw new IOException("No se pudo confirmar el registro de recuperación; no se modifica Windows.");
    }
    private static string Title(string category) => OptimizationCategories.All.FirstOrDefault(x => x.Id == category)?.Title ?? category;

    // Importa el registro único de RC13 al diario de RC14 sin perder la recuperación.
    internal bool MigrateLegacy()
    {
        lock (Sync)
        {
            var legacy = store.Read<LegacyPowerChange>(LegacyKey);
            if (legacy is null)
                return false;
            if (legacy.Plan == Guid.Empty)
                return false;
            bool boost = legacy.Kind == "boost";
            var id = boost ? CpuBoostCheck : CpuMaxCheck;
            if (!Journal().Any(x => x.Origin == "RC13" && x.CheckId == id && x.Date == legacy.Date))
            {
                var change = new OptimizationChange(Guid.NewGuid(), id, OptimizationCategories.CpuLimits,
                    boost ? "Turbo de CPU con corriente" : "Máximo de CPU con corriente", legacy.Plan,
                    legacy.Previous.ToString(), legacy.Applied.ToString(), legacy.Date, ChangeStatus.Verified, "RC13",
                        "Importado del registro de recuperación de RC13.",
                    boost ? PowerIds.BoostName(legacy.Previous) : legacy.Previous + " %", boost ? PowerIds.BoostName(legacy.Applied) : legacy.Applied + " %");
                Upsert(change);
            }
            store.Write<LegacyPowerChange?>(LegacyKey, null);
            return true;
        }
    }

    // ───────────── Detección y evaluación (sin efectos) ─────────────
    internal OptimizationCheck[] Plan()
    {
        var policy = Policy();
        var ctx = context();
        var state = State();
        var now = clock();
        var plan = power.ActivePlan();
        var raw = new List<OptimizationCheck>();
        if (plan is not Guid p)
        {
            raw.Add(new(PlanCheck, OptimizationCategories.Energy, "Plan de energía", "—", "—", CheckState.NoData,
                "Windows no informó el plan activo.", Guid.Empty));
            raw.Add(new(ModeCheck, OptimizationCategories.Energy, "Modo de energía", "—", "—", CheckState.NoData,
                "Sin plan activo no se puede evaluar.", Guid.Empty));
            raw.Add(new(CpuMaxCheck, OptimizationCategories.CpuLimits, "Máximo de CPU con corriente", "—", "—", CheckState.NoData,
                "Sin plan activo.", Guid.Empty));
            raw.Add(new(CpuBoostCheck, OptimizationCategories.CpuLimits, "Turbo de CPU con corriente", "—", "—", CheckState.NoData,
                "Sin plan activo.", Guid.Empty));
        }
        else
        {
            // Plan base
            if (p == PowerIds.PowerSaver)
                raw.Add(power.PlanExists(PowerIds.Balanced)
                    ? new(PlanCheck, OptimizationCategories.Energy, "Plan de energía", PowerIds.PlanName(p),
PowerIds.PlanName(PowerIds.Balanced), CheckState.Fix, "El plan Economizador limita el rendimiento con corriente.", p, p.ToString(),
                        PowerIds.Balanced.ToString())
                    : new(PlanCheck, OptimizationCategories.Energy, "Plan de energía", PowerIds.PlanName(p), "—", CheckState.Unsupported,
                        "El plan Equilibrado no está disponible en este equipo.", p));
            else if (p == PowerIds.Balanced || PowerIds.IsPerformancePlan(p))
                raw.Add(new(PlanCheck, OptimizationCategories.Energy, "Plan de energía", PowerIds.PlanName(p), PowerIds.PlanName(p),
CheckState.Correct, p == PowerIds.Balanced ? "Plan recomendado por Windows; el modo de energía decide el rendimiento." : "El plan ya prioriza rendimiento.",
                    p));
            else
                raw.Add(new(PlanCheck, OptimizationCategories.Energy, "Plan de energía", PowerIds.PlanName(p), PowerIds.PlanName(p),
                    CheckState.Info, "Plan del fabricante o personalizado; ConfigMiPC no lo reemplaza.", p));

            // Modo de energía (overlay de Windows 11)
            if (PowerIds.IsPerformancePlan(p))
                raw.Add(new(ModeCheck, OptimizationCategories.Energy, "Modo de energía", "Lo controla el plan", "—", CheckState.Correct,
                    "Con un plan de alto rendimiento Windows no usa el selector de modo.", p));
            else if (p == PowerIds.PowerSaver)
                raw.Add(new(ModeCheck, OptimizationCategories.Energy, "Modo de energía", "Lo controla el plan", "Mejor rendimiento",
                    CheckState.Deferred, "Se evalúa después de volver al plan Equilibrado.", p));
            else if (power.PowerMode() is not Guid mode)
                raw.Add(new(ModeCheck, OptimizationCategories.Energy, "Modo de energía", "No disponible", "—", CheckState.Unsupported,
                    "Windows no expone el modo de energía en este equipo.", p));
            else if (mode == PowerIds.ModeBestPerformance)
                raw.Add(new(ModeCheck, OptimizationCategories.Energy, "Modo de energía", PowerIds.ModeName(mode), PowerIds.ModeName(mode),
                    CheckState.Correct, "Ya está en el modo de mayor rendimiento con corriente.", p));
            else
                raw.Add(new(ModeCheck, OptimizationCategories.Energy, "Modo de energía", PowerIds.ModeName(mode), "Mejor rendimiento",
CheckState.Fix, "Con corriente, «Mejor rendimiento» deja que el procesador suba de frecuencia antes.", p, mode.ToString(),
                    PowerIds.ModeBestPerformance.ToString()));

            // Máximo del procesador con corriente
            var max = power.ReadAc(p, PowerIds.ProcessorSubgroup, PowerIds.ProcessorMaximum);
            raw.Add(max switch
            {
                null or 0 or > 100 => new(CpuMaxCheck, OptimizationCategories.CpuLimits, "Máximo de CPU con corriente", max is null ? "—" : max +
                    " %", "100 %", CheckState.NoData, "Windows no devolvió un valor válido.", p),
                100 => new(CpuMaxCheck, OptimizationCategories.CpuLimits, "Máximo de CPU con corriente", "100 %", "100 %", CheckState.Correct,
                    "Sin tope configurado.", p),
                _ => new(CpuMaxCheck, OptimizationCategories.CpuLimits, "Máximo de CPU con corriente", max + " %", "100 %", CheckState.Fix,
                    max == 99
                        ? "Un 99 % suele usarse para apagar el Turbo; " +
                          "corrígelo solo si no lo pusiste por temperatura."
                        : "El plan limita el procesador por debajo de su capacidad.", p, max.Value.ToString(), "100")
            });

            // Modo Turbo con corriente
            var boost = power.ReadAc(p, PowerIds.ProcessorSubgroup, PowerIds.ProcessorBoost);
            raw.Add(boost switch
            {
                null => new(CpuBoostCheck, OptimizationCategories.CpuLimits, "Turbo de CPU con corriente", "Oculto", "—", CheckState.NoData,
                    "El ajuste está oculto o el procesador no lo expone.", p),
                0 => new(CpuBoostCheck, OptimizationCategories.CpuLimits, "Turbo de CPU con corriente", PowerIds.BoostName(0),
                    PowerIds.BoostName(1), CheckState.Fix, "El Turbo está deshabilitado en el plan activo.", p, "0", "1"),
                _ => new(CpuBoostCheck, OptimizationCategories.CpuLimits, "Turbo de CPU con corriente", PowerIds.BoostName(boost.Value),
                    PowerIds.BoostName(boost.Value), CheckState.Correct, "Turbo permitido; el fabricante conserva sus límites térmicos.", p)
            });
        }
        return raw.Select(c => Gate(c, policy, ctx, state, now)).ToArray();
    }

    // Aplica autorización, contexto y conflictos solo a los ajustes que necesitan corrección.
    private static OptimizationCheck Gate(OptimizationCheck c, OptimizationPolicy policy, OptimizationContext ctx, OptimizationState state, DateTimeOffset now)
    {
        if (c.State != CheckState.Fix)
            return c;
        if (state.Conflicts.TryGetValue(c.Id, out var conflict) && conflict.PausedUntil > now)
            return c with
            {
                State = CheckState.Conflict,
                Reason = $"Otro programa o tú lo cambiaron de nuevo; pausa hasta {conflict.PausedUntil:g}."
            };
        if (ctx.OnAc != true)
            return c with
            {
                State = CheckState.Deferred,
                Reason = ctx.OnAc is null ? "No se pudo confirmar si hay corriente." : "Solo se corrige con el cargador conectado; la batería no se toca."
            };
        if (ctx.SavingProfile)
            return c with
            {
                State = CheckState.Deferred,
                Reason = "Perfil «Ahorro energético» seleccionado."
            };
        if (ctx.GameOrRecording)
            return c with
            {
                State = CheckState.Deferred,
                Reason = "Juego u OBS activo; se aplicará al terminar la sesión."
            };
        if (ctx.OtherPending is not null)
            return c with
            {
                State = CheckState.Deferred,
                Reason = ctx.OtherPending
            };
        if (!policy.Allows(c.Category))
            return c with
            {
                State = CheckState.NeedsPermission,
                Reason = c.Reason + " Autoriza «" + Title(c.Category) + "» para corregirlo."
            };
        return c;
    }

    internal OptimizationSummary Summary(OptimizationCheck[]? checks = null)
    {
        checks ??= Plan();
        var policy = Policy();
        var state = State();
        return new(
            checks.Count(c => c.State is CheckState.Correct or CheckState.Info),
            checks.Count(c => c.State is CheckState.Fix or CheckState.NeedsPermission),
            checks.Count(c => c.State is CheckState.NoData or CheckState.Unsupported),
            checks.Count(c => c.State is CheckState.Deferred or CheckState.Conflict),
            ActiveChanges().Length, policy.Automatic, policy.HasConsent, state.LastResult, state.LastRun, policy.Automatic ? state.NextReview : null);
    }

    // ───────────── Aplicación ─────────────
    /// <summary>Aplica todas las correcciones autorizadas. origin: "Manual" o "Guardian".</summary>
    internal OptimizationRun Apply(string origin, CancellationToken token, string[]? onlyCategories = null)
    {
        lock (Sync)
        {
            MigrateLegacy();
            var automatic = origin != "Manual";
            var applied = new List<OptimizationChange>();
            var attempted = new HashSet<string>();
            for (int round = 0; round < 6; round++)
            {
                token.ThrowIfCancellationRequested();
                var checks = Plan();
                var next = checks.FirstOrDefault(c => c.State == CheckState.Fix && !attempted.Contains(c.Id) &&
                    (onlyCategories is null || onlyCategories.Contains(c.Category)));
                if (next is null)
                    break;
                attempted.Add(next.Id);
                // Un ajuste que restauraste a mano no se reaplica solo; Optimizar todo sí lo vuelve a aplicar.
                if (automatic && State().UserRestored!.Contains(next.Id))
                    continue;
                if (!RegisterReversal(next, automatic))
                    continue;
                var change = ApplyOne(next, origin);
                applied.Add(change);
                if (!automatic && change.Status == ChangeStatus.Verified)
                {
                    var st = State();
                    store.Write(StateKey, st with
                    {
                        UserRestored = st.UserRestored!.Where(x => x != next.Id).ToArray()
                    });
                }
            }
            var after = Plan();
            int ok = applied.Count(x => x.Status == ChangeStatus.Verified);
            int failed = applied.Count - ok;
            string message = applied.Count == 0
                ? (after.Any(c => c.State == CheckState.Fix) ? "No se aplicó ningún cambio." : after.Any(c =>
c.State == CheckState.NeedsPermission) ? "Sin cambios: hay ajustes que necesitan tu permiso." : after.Any(c =>
                    c.State is CheckState.Deferred or CheckState.Conflict)
                    ? "Sin cambios ahora: hay ajustes en espera."
                    : "Todo correcto; no hacía falta cambiar nada.")
                : $"{ok} ajuste(s) aplicados y verificados" + (failed > 0 ? $" · {failed} sin confirmar" : "") + ".";
            var state = State();
            store.Write(StateKey, state with
            {
                LastRun = clock(),
                LastResult = message
            });
            return new(applied.ToArray(), after, message);
        }
    }

    // Detecta si un ajuste que ConfigMiPC aplicó fue revertido desde fuera. En modo automático,
    // dos reversiones en 24 h pausan ese ajuste para no pelear con el usuario, Windows o el fabricante.
    private bool RegisterReversal(OptimizationCheck check, bool automatic)
    {
        var previous = ActiveChanges().FirstOrDefault(x => x.CheckId == check.Id && x.Plan == check.Plan && x.Status == ChangeStatus.Verified);
        var state = State();
        var now = clock();
        if (previous is null)
            return true;
        if (check.Before == previous.After)
            return true;
        Upsert(previous with
        {
            Status = ChangeStatus.KeptExternal,
            Detail = "El valor cambió fuera de ConfigMiPC después de aplicarlo."
        });
        if (!automatic)
        {
            state.Conflicts.Remove(check.Id);
            store.Write(StateKey, state);
            return true;
        }
        state.Conflicts.TryGetValue(check.Id, out var info);
        info = info is null || now - info.First > ConflictPause ? new ConflictInfo(1, now, null) : info with
        {
            Count = info.Count + 1
        };
        if (info.Count >= 2)
        {
            info = info with
            {
                PausedUntil = now + ConflictPause
            };
            state.Conflicts[check.Id] = info;
            store.Write(StateKey, state);
            store.History(check.Title, "Cambiado de nuevo fuera de ConfigMiPC; se pausa 24 h para no insistir.");
            return false;
        }
        state.Conflicts[check.Id] = info;
        store.Write(StateKey, state);
        return true;
    }

    private OptimizationChange ApplyOne(OptimizationCheck check, string origin)
    {
        // Revalidar justo antes de escribir.
        var fresh = Plan().FirstOrDefault(c => c.Id == check.Id);
        if (fresh is null || fresh.State != CheckState.Fix || fresh.Before != check.Before || fresh.Plan != check.Plan || check.Before is null ||
            check.After is null)
            throw new IOException("El estado cambió durante la revisión; vuelve a intentarlo.");
        var change = new OptimizationChange(Guid.NewGuid(), check.Id, check.Category, check.Title, check.Plan, check.Before, check.After,
            clock(), ChangeStatus.Backed, origin, "Valor anterior guardado.", check.Current, check.Target);
        Upsert(change); // sin respaldo confirmado no se escribe nada
        uint rc;
        try
        {
            rc = Write(check.Id, check.Plan, check.After);
        }
        catch (Exception ex) { rc = uint.MaxValue; change = change with { Detail = "Error al escribir: " + ex.Message }; }
        if (rc == 0 && Read(check.Id, check.Plan) == check.After)
        {
            change = change with
            {
                Status = ChangeStatus.Verified,
                Detail = "Valor releído y confirmado."
            };
            Upsert(change);
            store.History(
                check.Title,
                $"{check.Current} → {check.Target} · verificado ({origin}). " +
                "La verificación del ajuste no demuestra por sí sola más velocidad.");
            return change;
        }
        // No confirmado: intentar dejar el valor anterior si Windows aplicó algo distinto.
        string reason =
            rc == 5
                ? "Windows pidió permisos de administrador."
                : rc == 50
                    ? "Windows no admite este ajuste."
                    : rc != 0
                        ? $"Windows rechazó el ajuste (código {rc})."
                        : "La lectura posterior no coincide.";
        var now = Read(check.Id, check.Plan);
        if (now == check.Before)
        {
            change = change with
            {
                Status = ChangeStatus.Reverted,
                Detail = reason + " No quedó ningún cambio."
            };
        }
        else
        {
            try
            {
                if (Write(check.Id, check.Plan, check.Before) == 0 && Read(check.Id, check.Plan) == check.Before)
                    change = change with
                    {
                        Status = ChangeStatus.Reverted,
                        Detail = reason + " Se devolvió el valor anterior."
                    };
                else
                    change = change with
                    {
                        Status = ChangeStatus.NotVerified,
                        Detail = reason + " Revisa y restaura desde ConfigMiPC."
                    };
            }
            catch { change = change with { Status = ChangeStatus.NotVerified, Detail = reason + " Revisa y restaura desde ConfigMiPC." }; }
        }
        Upsert(change);
        store.History(check.Title, $"{check.Current} → {check.Target} · {change.Status}: {change.Detail}");
        return change;
    }

    // ───────────── Restauración ─────────────
    internal OptimizationChange Restore(Guid id)
    {
        lock (Sync)
        {
            MigrateLegacy();
            var change = Journal().FirstOrDefault(x => x.Id == id) ?? throw new IOException("Cambio no encontrado.");
            if (!ChangeStatus.IsActive(change.Status))
                return change;
            var now = Read(change.CheckId, change.Plan);
            OptimizationChange result;
            if (now == change.Before)
                result = change with
                {
                    Status = ChangeStatus.Restored,
                    Detail = "Ya tenía el valor anterior."
                };
            else if (now != change.After)
                result = change with
                {
                    Status = ChangeStatus.KeptExternal,
                    Detail = "El valor cambió después; no se sobrescribe tu cambio."
                };
            else if (change.CheckId == PlanCheck && !power.PlanExists(Guid.Parse(change.Before)))
                result = change with
                {
                    Status = ChangeStatus.NotVerified,
                    Detail = "El plan anterior ya no existe."
                };
            else
            {
                var rc = Write(change.CheckId, change.Plan, change.Before);
                result = rc == 0 && Read(change.CheckId, change.Plan) == change.Before
                    ? change with
                    {
                        Status = ChangeStatus.Restored,
                        Detail = "Valor anterior restaurado y confirmado."
                    }
                    : change with
                    {
                        Status = ChangeStatus.NotVerified,
                        Detail = $"No se confirmó la restauración (código {rc}). Se conserva el registro."
                    };
            }
            Upsert(result);
            if (result.Status == ChangeStatus.Restored)
            {
                var st = State();
                store.Write(StateKey, st with
                {
                    UserRestored = st.UserRestored!.Append(change.CheckId).Distinct().ToArray()
                });
            }
            store.History(change.Title, $"Restauración: {result.Status} · {result.Detail}");
            return result;
        }
    }
    internal OptimizationChange[] RestoreAll()
    {
        var list = new List<OptimizationChange>();
        foreach (var c in ActiveChanges().OrderByDescending(x => x.Date))
            list.Add(Restore(c.Id));
        if (list.Count > 0)
        {
            var policy = Policy();
            if (policy.Automatic)
                store.Write(PolicyKey, policy with
                {
                    Automatic = false
                }); // evitar reaplicar en el siguiente ciclo
            var state = State();
            store.Write(StateKey, state with
            {
                LastResult = $"Restauración: {list.Count(x => x.Status == ChangeStatus.Restored)} de {list.Count} confirmadas."
            });
        }
        return list.ToArray();
    }

    // ───────────── Mantenimiento automático (Guardian) ─────────────
    internal OptimizationRun? Maintain(CancellationToken token, TimeSpan interval)
    {
        var policy = Policy();
        if (!policy.Automatic || !policy.HasConsent)
            return null;
        var run = Apply("Guardian", token);
        var state = State();
        store.Write(StateKey, state with
        {
            NextReview = clock() + interval
        });
        return run;
    }
    internal void ScheduleNext(TimeSpan interval)
    {
        var state = State();
        store.Write(StateKey, state with
        {
            NextReview = clock() + interval
        });
    }

    // ───────────── Lectura/escritura por tipo de ajuste ─────────────
    private string? Read(string checkId, Guid plan) => checkId switch
    {
        PlanCheck => power.ActivePlan()?.ToString(),
        ModeCheck => power.PowerMode()?.ToString(),
        CpuMaxCheck => power.ReadAc(plan, PowerIds.ProcessorSubgroup, PowerIds.ProcessorMaximum)?.ToString(),
        CpuBoostCheck => power.ReadAc(plan, PowerIds.ProcessorSubgroup, PowerIds.ProcessorBoost)?.ToString(),
        _ => null
    };
    private uint Write(string checkId, Guid plan, string value) => checkId switch
    {
        PlanCheck => power.SetActivePlan(Guid.Parse(value)),
        ModeCheck => power.SetPowerMode(Guid.Parse(value)),
        CpuMaxCheck => power.WriteAc(plan, PowerIds.ProcessorSubgroup, PowerIds.ProcessorMaximum, uint.Parse(value)),
        CpuBoostCheck => power.WriteAc(plan, PowerIds.ProcessorSubgroup, PowerIds.ProcessorBoost, uint.Parse(value)),
        _ => throw new IOException("Ajuste desconocido.")
    };
}

// Misma forma JSON que PowerLimitChange de RC13 (processor-limit-recovery).
internal sealed record LegacyPowerChange(Guid Plan, uint Previous, uint Applied, DateTimeOffset Date, string? Kind);
