using System.IO;
using System.Runtime.InteropServices;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record PowerLimitReading(Guid Plan, uint? Ac, uint? Dc, uint? FrequencyAc, uint? FrequencyDc, uint? BoostAc = null, uint? BoostDc = null);
internal sealed record PowerLimitChange(Guid Plan, uint Previous, uint Applied, DateTimeOffset Date, string Kind = "maximum");
internal static class PowerLimitReview
{
    private const string Key = "processor-limit-recovery";
    private static Guid Subgroup = new("54533251-82be-4824-96c1-47b60b740d00");
    private static Guid Maximum = new("bc5038f7-23e0-4960-96da-33abaf5935ec");
    private static Guid Boost = new("be337238-0d82-4146-a960-4f3749d470c7");
    private static Guid Frequency = new("75b0ae3f-bce0-45a7-8c89-c9611c25e100");
    [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr key, out IntPtr scheme);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr ptr);
    [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(IntPtr key, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerReadDCValueIndex(IntPtr key, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(IntPtr key, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr key, ref Guid scheme);
    private static Guid Active()
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out var ptr) != 0 || ptr == IntPtr.Zero)
            throw new IOException("No se pudo consultar el plan activo.");
        try
        {
            return Marshal.PtrToStructure<Guid>(ptr);
        }
        finally { LocalFree(ptr); }
    }
    private static uint? Read(Guid plan, Guid setting, bool ac)
    {
        uint value;
        var code = ac ? PowerReadACValueIndex(IntPtr.Zero, ref plan, ref Subgroup, ref setting, out value) : PowerReadDCValueIndex(IntPtr.Zero, ref plan, ref Subgroup, ref setting, out value);
        return code == 0 ? value : null;
    }
    private static uint? Percent(uint? value) => value is <= 100 ? value : null;
    internal static PowerLimitReading? Current()
    {
        try
        {
            var p = Active();
            var r = new PowerLimitReading(p, Percent(Read(p, Maximum, true)), Percent(Read(p, Maximum, false)), Read(p, Frequency, true), Read(p, Frequency, false), Read(p, Boost, true), Read(p, Boost, false));
            return Active() == p ? r : null;
        }
        catch { return null; }
    }
    internal static PowerLimitChange? Pending() => LocalDatabase.Default.Read<PowerLimitChange>(Key);
    private static void Save(PowerLimitChange? value) => LocalDatabase.Default.Write<PowerLimitChange?>(Key, value);
    internal static bool IsRestricted(uint? value) => value is >= 1 and < 100;
    internal static bool CanApply(PowerLimitReading? reading) => reading is not null && reading.Plan != Guid.Empty && IsRestricted(reading.Ac);
    internal static bool CanApplyBoost(PowerLimitReading? reading) => reading is { Ac: 100, BoostAc: 0 } && reading.Plan != Guid.Empty;
    internal static string ChangeLabel(PowerLimitChange change) => change.Kind == "boost" ? "Turbo CPU con corriente" : "Máximo CPU con corriente";
    private static void Guard(bool applying)
    {
        if (GamingSession.KnownGameOrRecordingRunning() || GamingTuning.Pending() is not null || ProfileService.Load().BeforePlan is not null)
            throw new IOException("Cierra juego/OBS y restaura primero los ajustes de energía o Gaming pendientes.");
        if (applying && (System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus != System.Windows.Forms.PowerLineStatus.Online || ProfileService.Load().Name == "Ahorro energético"))
            throw new IOException("Conecta la alimentación y revisa el perfil de ahorro antes de cambiar el máximo de CPU.");
    }
    private static void Write(Guid plan, uint before, uint value, Guid setting)
    {
        if (Active() != plan || Read(plan, setting, true) != before)
            throw new IOException("El plan o valor cambió. No se sobrescribe.");
        var rc = PowerWriteACValueIndex(IntPtr.Zero, ref plan, ref Subgroup, ref setting, value);
        if (rc != 0)
            throw new IOException("Windows rechazó el ajuste: " + rc + ".");
        if (Active() != plan)
            throw new IOException("El plan activo cambió; conserva el registro y revisa manualmente.");
        rc = PowerSetActiveScheme(IntPtr.Zero, ref plan);
        if (rc != 0 || Active() != plan || Read(plan, setting, true) != value)
            throw new IOException("No se confirmó el ajuste; conserva el registro de recuperación.");
    }
    internal static void Apply(PowerLimitReading expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Guard(true);
        if (Pending() is not null || !CanApply(expected) || Current() != expected)
            throw new IOException("Vuelve a diagnosticar o restaura el ajuste anterior.");
        var record = new PowerLimitChange(expected.Plan, expected.Ac!.Value, 100, DateTimeOffset.Now);
        Save(record); // Persist before modifying Windows, including interrupted changes.
        token.ThrowIfCancellationRequested();
        Guard(true);
        Write(record.Plan, record.Previous, record.Applied, Maximum);
        LocalHistory.Add("Aprovechamiento", "Máximo CPU con corriente", $"{record.Previous}% → 100%; valor comprobado. Recuperación disponible.");
    }
    internal static void ApplyBoost(PowerLimitReading expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Guard(true);
        if (Pending() is not null || !CanApplyBoost(expected) || Current() != expected)
            throw new IOException("Vuelve a diagnosticar o restaura el ajuste anterior.");
        var record = new PowerLimitChange(expected.Plan, 0, 1, DateTimeOffset.Now, "boost");
        Save(record);
        token.ThrowIfCancellationRequested();
        Guard(true);
        Write(record.Plan, record.Previous, record.Applied, Boost);
        LocalHistory.Add("Aprovechamiento", ChangeLabel(record), "Modo desactivado → habilitado (1); valor comprobado. No acredita aumento de frecuencia real. Recuperación disponible.");
    }
    internal static void Restore(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Guard(false);
        var p = Pending() ?? throw new IOException("No hay ajuste pendiente.");
        bool boost = p.Kind == "boost";
        bool valid = boost ? p.Previous == 0 && p.Applied == 1 : (string.IsNullOrEmpty(p.Kind) || p.Kind == "maximum") && IsRestricted(p.Previous) && p.Applied == 100;
        if (p.Plan == Guid.Empty || !valid || Active() != p.Plan)
            throw new IOException("Activa el plan original y revisa el registro.");
        var setting = boost ? Boost : Maximum;
        var now = Read(p.Plan, setting, true);
        if (now == p.Applied)
            Write(p.Plan, p.Applied, p.Previous, setting);
        else if (now != p.Previous)
            throw new IOException("El valor cambió externamente; no se sobrescribe.");
        else
        {
            var plan = p.Plan;
            if (PowerSetActiveScheme(IntPtr.Zero, ref plan) != 0)
                throw new IOException("No se confirmó el plan original.");
        }
        if (Active() != p.Plan || Read(p.Plan, setting, true) != p.Previous)
            throw new IOException("Restauración no verificada.");
        Save(null);
        LocalHistory.Add("Aprovechamiento", ChangeLabel(p), "Valor anterior restaurado y comprobado.");
    }
}
