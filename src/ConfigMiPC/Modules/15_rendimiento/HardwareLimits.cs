using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

using ConfigMiPC.Core;

using Microsoft.Win32;
namespace ConfigMiPC.Modules;

internal sealed record LimitFinding(string Name, string Value, string State, string Detail, string Action = "");
internal sealed record LimitSnapshot(DateTimeOffset Date, LimitFinding[] Findings, PowerLimitReading? Power);
internal static class HardwareLimits
{
    internal const string Configured = "Restricción configurada", Possible = "Revisar", Clear = "Sin restricción observada",
        Unknown = "No comprobado", Info = "Informativo";
    internal static string[] BootFlags(string raw) => raw.Split('\n').Select(l => l.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        .Where(a => a.Length >= 2 && (a[0].Equals("onecpu", StringComparison.OrdinalIgnoreCase)
            ? new[] { "yes", "true", "sí", "si", "1" }.Contains(a[1], StringComparer.OrdinalIgnoreCase)
            : new[] { "numproc", "truncatememory", "removememory", "maxmem" }.Contains(a[0], StringComparer.OrdinalIgnoreCase) && a[1] != "0" && a[1] != "0x0"))
        .Select(a => string.Join(" ", a)).Take(12).ToArray();
    internal static LimitFinding Memory(ulong? installed, ulong? usable)
    {
        if (installed is not ulong i || usable is not ulong u || i == 0 || u == 0 || u > i)
            return new("RAM reconocida", "No comparable", Unknown, "No se obtuvo una capacidad instalada y utilizable comparable.");
        var ratio = (double)u / i;
        return new("RAM reconocida", $"{u / 1048576d:N1} / {i / 1048576d:N1} GB", ratio < .90 && i - u > 524288 ? Possible : Clear,
            $"Diferencia: {(i - u) / 1048576d:N2} GB. La reserva de firmware o GPU integrada puede ser normal; no demuestra un limitador.", "boot");
    }
    internal static LimitFinding Maximum(string label, uint? value, bool ac) => new(label, value is uint v ? $"{v}%" : "No disponible",
        value is null or 0 ? Unknown : PowerLimitReview.IsRestricted(value) ? Configured : Clear,
        ac ? "Máximo del plan con corriente. Un valor inferior puede ser intencional para controlar temperatura o ruido. No fija el uso mínimo." : "Máximo con batería; se conserva para autonomía y seguridad.");
    internal static LimitFinding Frequency(string label, uint? value) => new(label,
value is null ? "No disponible" : value == 0 ? "Valor 0 (sin tope registrado)" : value + " MHz",
value is null ? Unknown : value == 0 ? Clear : Configured,
        "Tope configurado para la clase estándar del plan; no mide frecuencia real ni todas las clases híbridas.");
    internal static LimitFinding BoostMode(string label, uint? value, bool ac) => new(label,
value is null ? "No disponible" : value == 0 ? "Desactivado" : $"Modo {value} habilitado",
value is null ? Unknown : value == 0 ? (ac ? Configured : Info) : Info,
        "Modo PERFBOOSTMODE del plan de Windows. No confirma Turbo efectivo ni límites térmicos/eléctricos. La batería se conserva.", "power");
    internal static LimitFinding MemorySpeed(string cpu, uint nominal, uint configured)
    {
        if (nominal == 0 || configured == 0)
            return new("RAM · velocidad", "No disponible", Unknown, "Sin datos comparables.");
        bool known = Regex.IsMatch(cpu, @"\bi7-9750H\b", RegexOptions.IgnoreCase);
        uint expected = known ? Math.Min(nominal, 2666u) : nominal;
        return new("RAM · velocidad", $"{configured}/{nominal} MT/s", configured + 2 < expected ? Possible : Info,
            known ? $"Intel i7-9750H: máximo oficial DDR4-2666 MT/s (Intel ARK). Objetivo de referencia: {expected} MT/s; se acepta redondeo WMI. La placa puede imponer otros límites." : "Velocidad nominal del módulo no garantiza compatibilidad del procesador o placa; verificar fabricante antes de cambiar.");
    }
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    private struct Mode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(84)] public uint Orientation;
        [FieldOffset(168)] public uint Bits;
        [FieldOffset(172)] public uint Width;
        [FieldOffset(176)] public uint Height;
        [FieldOffset(180)] public uint Flags;
        [FieldOffset(184)] public uint Hz;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsW")]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool EnumMode(string? device, int index, ref Mode mode);
    private static LimitFinding Display()
    {
        var current = new Mode { Size = 220 };
        if (!EnumMode(null, -1, ref current) || current.Hz <= 1 || current.Width == 0)
            return new("Monitor principal", "No disponible", Unknown, "Consulta la pantalla avanzada de Windows.", "display");
        uint maximum = current.Hz;
        bool completed = false;
        for (int i = 0; i < 512; i++)
        {
            var m = new Mode { Size = 220 };
            if (!EnumMode(null, i, ref m))
            {
                completed = true;
                break;
            }
            if (m.Width == current.Width && m.Height == current.Height && m.Orientation == current.Orientation && m.Bits == current.Bits &&
                m.Flags == current.Flags && m.Hz > maximum && m.Hz <= 1000)
                maximum = m.Hz;
        }
        return new("Monitor principal", $"{current.Hz} / {maximum} Hz", maximum > current.Hz ? Possible : completed ? Info : Unknown,
            $"Modos enumerados a {current.Width}×{current.Height}, mismo formato. Windows debe confirmar compatibilidad; frecuencia menor puede ahorrar energía.", "display");
    }
    private static LimitFinding Gpu()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences");
            var entries = key?.GetValueNames().Where(n => n.Length >= 3 && char.IsAsciiLetter(n[0]) && n[1] == ':' && n[2] == '\\' &&
Path.IsPathFullyQualified(n) && File.Exists(n) && key.GetValue(n) is string s && Regex.IsMatch(s, @"(?:^|;)GpuPreference=1(?:;|$)",
                RegexOptions.IgnoreCase)).Take(12).Select(n => Path.GetFileName(n)).ToArray() ?? [];
            return new("Preferencias GPU", entries.Length > 0 ? $"{entries.Length} aplicaciones en ahorro" : "Sin preferencia de ahorro detectada",
                entries.Length > 0 ? Possible : Info,
                (entries.Length > 0 ? string.Join(", ", entries) + ". " : "") +
"Preferencias de ejecutables encontrados; no confirma GPU efectiva, FPS ni límites del controlador. Elegir alto rendimiento solo para aplicaciones concretas.",
                    "gpu");
        }
        catch { return new("Preferencias GPU", "No disponible", Unknown, "Revisa gráficos en Windows.", "gpu"); }
    }
    internal static async Task<LimitSnapshot> Capture(CancellationToken token, DiagnosticProvider? physical = null)
    {
        var list = new List<LimitFinding>();
        token.ThrowIfCancellationRequested();
        list.Add(Memory(NativeHardware.InstalledMemoryKiB(), NativeHardware.UsableMemoryKiB()));
        var power = PowerLimitReview.Current();
        list.Add(Maximum("CPU · máximo con corriente", power?.Ac, true));
        list.Add(Maximum("CPU · máximo con batería", power?.Dc, false));
        list.Add(Frequency("CPU · frecuencia máxima con corriente", power?.FrequencyAc));
        list.Add(Frequency("CPU · frecuencia máxima con batería", power?.FrequencyDc));
        list.Add(BoostMode("CPU · Turbo con corriente", power?.BoostAc, true));
        list.Add(BoostMode("CPU · Turbo con batería", power?.BoostDc, false));
        try
        {
            var bcd = await WindowsQuery.Run("bcdedit.exe", ["/enum", "{current}"], token, 8);
            var flags = BootFlags(bcd);
            list.Add(new("Arranque · RAM y núcleos", flags.Length > 0 ? string.Join(" · ", flags) : "Sin parámetros conocidos",
                flags.Length > 0 ? Possible : Clear,
                "Parámetros explícitos de la entrada actual; se debe verificar si reducen capacidad. No se edita BCD automáticamente; un cambio puede afectar BitLocker o el arranque.", "boot"));
        }
        catch (OperationCanceledException) { throw; }
        catch { list.Add(new("Arranque · RAM y núcleos", "Consulta no disponible", Unknown,
            "Puede requerir permisos administrativos. No se presupone ausencia de límites.", "boot")); }
        token.ThrowIfCancellationRequested();
        list.Add(Display());
        list.Add(Gpu());
        try
        {
            var providers = await DiagnosticProviders.Batch(["cpu", "ram", "paging", "pagefiles"], """
Check 'cpu' { Get-CimInstance Win32_Processor -OperationTimeoutSec 4 | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed }
Check 'ram' { Get-CimInstance Win32_PhysicalMemory -OperationTimeoutSec 4 | Select-Object -First 16 Speed,ConfiguredClockSpeed }
Check 'paging' { Get-CimInstance Win32_ComputerSystem -OperationTimeoutSec 4 | Select-Object AutomaticManagedPagefile }
Check 'pagefiles' { Get-CimInstance Win32_PageFileUsage -OperationTimeoutSec 4 | Select-Object -First 8 AllocatedBaseSize,CurrentUsage }
""", token, 12);
            var storage = physical is not null ? new[] { physical with { Name = "storage" } } : await DiagnosticProviders.Batch(["storage"], """
Check 'storage' { Get-CimInstance -Namespace root/Microsoft/Windows/Storage -ClassName MSFT_PhysicalDisk -OperationTimeoutSec 5 | Select-Object -First 8 FriendlyName,@{n='BusType';e={switch([int]$_.BusType){7{'USB'} 11{'SATA'} 17{'NVMe'} 8{'RAID'} 10{'SAS'} default{[string]$_.BusType}}}},MediaType }
""", token, 9);
            providers = [.. providers, .. storage];
            AddProviders(list, providers);
        }
        catch (OperationCanceledException) { throw; }
        catch { AddProviders(list, []); }
        list.Add(new("GPU · FPS y potencia", "Revisión guiada", Unknown,
            "Los límites de FPS, potencia y temperatura dependen del juego y del controlador NVIDIA/AMD/Intel. No se alteran voltajes ni protecciones.", "gpu"));
        list.Add(new("Firmware y temperatura", "Protecciones conservadas", Unknown,
"XMP/EXPO, núcleos deshabilitados en BIOS, límites térmicos y eléctricos requieren identificación del modelo y revisión del fabricante. No se modifican."));
            
        return new(DateTimeOffset.Now, list.ToArray(), power);
    }
    private static JsonElement[] Rows(DiagnosticProvider[] data, string key) => data.FirstOrDefault(x => x.Name == key && x.Ok)?.Rows ?? [];
    private static uint Num(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number &&
        v.TryGetUInt32(out var n) ? n : 0;
    private static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.ToString() : "No disponible";
    private static void AddProviders(List<LimitFinding> list, DiagnosticProvider[] data)
    {
        string Why(string key) => data.FirstOrDefault(x => x.Name == key)?.Error ?? "Sin datos del proveedor.";
        var cpu = Rows(data, "cpu");
        var cores = cpu.Sum(x => (long)Num(x, "NumberOfCores"));
        var logical = cpu.Sum(x => (long)Num(x, "NumberOfLogicalProcessors"));
        var active = NativeHardware.ActiveLogicalProcessors();
        list.Add(new("CPU · núcleos reconocidos", logical > 0 && active > 0 ? $"{active} activos / {logical} informados" : "No comparable",
            logical > 0 && active > 0 ? (active < logical ? Possible : Info) : Unknown,
            $"{active} procesadores lógicos activos. " + (logical > 0 ? $"{cores} núcleos informados por WMI." : Why("cpu")) +
                " No acredita núcleos físicamente deshabilitados en firmware.", "boot"));
        var ram = Rows(data, "ram");
        var comparable = ram.Where(x => Num(x, "Speed") > 0 && Num(x, "ConfiguredClockSpeed") > 0).ToArray();
        var cpuName = string.Join(" ", cpu.Select(x => Text(x, "Name")));
        var speedResults = comparable.Select(x => MemorySpeed(cpuName, Num(x, "Speed"), Num(x, "ConfiguredClockSpeed"))).ToArray();
        list.Add(new("RAM · velocidad", speedResults.Length > 0 ? string.Join(" · ", speedResults.Select(x =>
x.Value).Distinct()) : "No disponible", speedResults.Length == 0 ? Unknown : speedResults.Any(x => x.State == Possible) ? Possible : Info,
            speedResults.Length == 0 ? Why("ram") : string.Join(" ", speedResults.Select(x => x.Detail).Distinct())));
        var paging = Rows(data, "paging");
        var pagefiles = Rows(data, "pagefiles");
        bool? auto = paging.Length > 0 && paging[0].TryGetProperty("AutomaticManagedPagefile", out var a) &&
            a.ValueKind is JsonValueKind.True or JsonValueKind.False ? a.GetBoolean() : null;
        list.Add(new("Memoria virtual", auto is null ? "No disponible" : auto.Value ? "Administrada por Windows" : "Configuración manual",
            auto is null ? Unknown : auto.Value ? Info : Possible, (auto is null ? Why("paging") + ". " : "") +
(pagefiles.Length > 0 ? $"Asignación observada: {pagefiles.Sum(x => (long)Num(x, "AllocatedBaseSize"))} MB. " : "Asignación no disponible. ") +
                "No se cambia automáticamente.", "paging"));
        var disks = Rows(data, "storage");
        list.Add(new("SSD · interfaz y rendimiento", disks.Length > 0 ? string.Join(" · ", disks.Select(x => Text(x, "FriendlyName") + " / " +
Text(x, "BusType"))) : "No disponible", disks.Length > 0 ? Info : Unknown,
            disks.Length == 0 ? Why("storage") : "Interfaz reportada; no verifica ancho de enlace ni velocidad esperada.", "storage"));
    }
}
