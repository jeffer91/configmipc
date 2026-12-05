using System.Runtime.InteropServices;
namespace ConfigMiPC.Modules;

// RC14: acceso mínimo a la configuración energética de Windows.
// Todas las lecturas y escrituras pasan por esta interfaz para poder probar el motor
// con un adaptador simulado sin modificar la energía real del equipo o del runner de CI.
internal interface IPowerPlatform
{
    Guid? ActivePlan();
    bool? OnAcPower();
    bool PlanExists(Guid plan);
    uint? ReadAc(Guid plan, Guid subgroup, Guid setting);
    /// <summary>Escribe el valor con corriente y, si el plan es el activo, lo vuelve a aplicar. Devuelve el código Win32 (0 = correcto).</summary>
    uint WriteAc(Guid plan, Guid subgroup, Guid setting, uint value);
    uint SetActivePlan(Guid plan);
    /// <summary>Modo de energía de Windows 11 con corriente (overlay). Null si Windows no lo expone.</summary>
    Guid? PowerMode();
    uint SetPowerMode(Guid mode);
}

internal static class PowerIds
{
    internal static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    internal static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    internal static readonly Guid Ultimate = new("e9a42b02-d5df-448d-aa00-03f14749eb61");
    internal static readonly Guid PowerSaver = new("a1841308-3541-4fab-bc81-f71556f20b4a");

    internal static readonly Guid ModeBestEfficiency = new("961cc777-2547-4f9d-8174-7d86181b8a7a");
    internal static readonly Guid ModeBetterBattery = new("3af9b8d9-7c97-431d-ad78-34a8bfea439f");
    internal static readonly Guid ModeBalanced = Guid.Empty;
    internal static readonly Guid ModeBestPerformance = new("ded574b5-45a0-4f42-8737-46345c09c238");

    internal static readonly Guid ProcessorSubgroup = new("54533251-82be-4824-96c1-47b60b740d00");
    internal static readonly Guid ProcessorMaximum = new("bc5038f7-23e0-4960-96da-33abaf5935ec");
    internal static readonly Guid ProcessorBoost = new("be337238-0d82-4146-a960-4f3749d470c7");

    internal static bool IsPerformancePlan(Guid plan) => plan == HighPerformance || plan == Ultimate;

    internal static string PlanName(Guid plan) =>
        plan == Balanced ? "Equilibrado" : plan == HighPerformance ? "Alto rendimiento" : plan == Ultimate ? "Máximo rendimiento" : plan == PowerSaver ? "Economizador" : "Personalizado (" + plan.ToString()[..8] + ")";

    internal static string ModeName(Guid mode) =>
        mode == ModeBestPerformance ? "Mejor rendimiento" : mode == ModeBalanced ? "Equilibrado" : mode == ModeBestEfficiency ? "Mejor eficiencia" : mode == ModeBetterBattery ? "Mejor batería" : "Desconocido (" + mode.ToString()[..8] + ")";

    internal static string BoostName(uint mode) => mode switch
    {
        0 => "Deshabilitado",
        1 => "Habilitado",
        2 => "Agresivo",
        3 => "Eficiente",
        4 => "Eficiente agresivo",
        5 => "Agresivo garantizado",
        6 => "Eficiente agresivo garantizado",
        _ => "Modo " + mode
    };
}

internal sealed class WindowsPowerPlatform : IPowerPlatform
{
    internal static WindowsPowerPlatform Instance { get; } = new();

    [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr key, out IntPtr scheme);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr key, ref Guid scheme);
    [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(IntPtr key, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(IntPtr key, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerReadFriendlyName(IntPtr key, ref Guid scheme, IntPtr group, IntPtr setting, IntPtr buffer, ref uint size);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr ptr);
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime;
    }
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    // Windows 11 24H2 y posteriores: modo de energía configurado por el usuario para corriente.
    [DllImport("powrprof.dll", EntryPoint = "PowerGetUserConfiguredACPowerMode")] private static extern uint GetUserAcMode(out Guid mode);
    [DllImport("powrprof.dll", EntryPoint = "PowerSetUserConfiguredACPowerMode")] private static extern uint SetUserAcMode(ref Guid mode);
    // Versiones anteriores: overlay efectivo (exportado por powrprof desde Windows 10 1709, sin documentación pública).
    [DllImport("powrprof.dll", EntryPoint = "PowerGetEffectiveOverlayScheme")] private static extern uint GetOverlay(out Guid mode);
    [DllImport("powrprof.dll", EntryPoint = "PowerSetActiveOverlayScheme")] private static extern uint SetOverlay(ref Guid mode);

    private int modeApi = -1; // -1 sin comprobar, 0 no disponible, 1 modo AC 24H2, 2 overlay

    public Guid? ActivePlan()
    {
        try
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out var ptr) != 0 || ptr == IntPtr.Zero)
                return null;
            try
            {
                return Marshal.PtrToStructure<Guid>(ptr);
            }
            finally { LocalFree(ptr); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }
    public bool? OnAcPower()
    {
        try
        {
            return GetSystemPowerStatus(out var s) ? s.ACLineStatus switch
            {
                1 => true,
                0 => false,
                _ => null
            } : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }
    public bool PlanExists(Guid plan)
    {
        try
        {
            uint size = 0;
            return PowerReadFriendlyName(IntPtr.Zero, ref plan, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref size) == 0 && size > 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }
    public uint? ReadAc(Guid plan, Guid subgroup, Guid setting)
    {
        try
        {
            return PowerReadACValueIndex(IntPtr.Zero, ref plan, ref subgroup, ref setting, out var value) == 0 ? value : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }
    public uint WriteAc(Guid plan, Guid subgroup, Guid setting, uint value)
    {
        var rc = PowerWriteACValueIndex(IntPtr.Zero, ref plan, ref subgroup, ref setting, value);
        if (rc != 0)
            return rc;
        // Windows aplica los índices modificados del plan activo al volver a activarlo.
        if (ActivePlan() == plan)
            rc = PowerSetActiveScheme(IntPtr.Zero, ref plan);
        return rc;
    }
    public uint SetActivePlan(Guid plan) => PowerSetActiveScheme(IntPtr.Zero, ref plan);

    public Guid? PowerMode()
    {
        if (modeApi is -1 or 1)
        {
            try
            {
                if (GetUserAcMode(out var m) == 0)
                {
                    modeApi = 1;
                    return m;
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
            if (modeApi == 1)
                return null;
        }
        if (modeApi is -1 or 2)
        {
            try
            {
                if (GetOverlay(out var m) == 0)
                {
                    modeApi = 2;
                    return m;
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        }
        if (modeApi == -1)
            modeApi = 0;
        return null;
    }
    public uint SetPowerMode(Guid mode)
    {
        if (PowerMode() is null)
            return 50; // ERROR_NOT_SUPPORTED
        try
        {
            return modeApi == 1 ? SetUserAcMode(ref mode) : SetOverlay(ref mode);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return 50; }
    }
}
