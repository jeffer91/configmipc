using System.Runtime.InteropServices;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record CompatibilityRow(string Component, string Observed, string Requirement, string Result);
internal static class GameCompatibility
{
    internal const string FcSource = "https://www.ea.com/games/ea-sports-fc/fc-26/system-requirements";
    internal const string PokeSource = "https://support.pokemmo.com/knowledgebase/article/hardware-support-matrix";
    internal static string MemoryResult(ulong? kib) => kib is null ? "No verificado" : kib >= 12UL * 1048576 ? "Alcanza RAM recomendada" : kib >= 8UL * 1048576 ? "Alcanza RAM mínima" : "Inferior a RAM mínima";
    internal static CompatibilityRow[] Read(string game)
    {
        var key = GamingPreferences.Canonical(game);
        var ram = NativeHardware.InstalledMemoryKiB();
        var system = VolumeService.Read().FirstOrDefault(v => v.IsSystem);
        var architecture = RuntimeInformation.OSArchitecture;
        var os = Environment.OSVersion.Version;
        var windows = architecture == Architecture.X64 && os.Build >= 10240 && os.Major == 10;
        var rows = new List<CompatibilityRow>{
            new("Windows",NativeHardware.Windows()+" · "+architecture,"Windows 10/11 x64",windows?"Familia y arquitectura compatibles; actualización no comprobada":"Revisar versión y arquitectura"),
            new("Procesador",NativeHardware.Cpu(),key=="FC26"?"Mín.: i5-6600K / Ryzen 5 1600. Rec.: i7-6700 / Ryzen 7 2700X":"x64 en Windows; revisar soporte oficial","Comparación de modelo pendiente"),
            new("Gráficos",NativeHardware.Graphics(),key=="FC26"?"Mín.: GTX 1050 Ti / RX 570. Rec.: GTX 1660 / RX 5600 XT":"Consultar matriz de soporte y API gráfica","Modelo, API y rendimiento no certificados")
        };
        if (key == "FC26")
        {
            rows.Add(new("RAM instalada", ram is ulong kb ? $"{kb / 1048576d:N2} GiB" : "No disponible", "8 GB mínimo; 12 GB recomendado", MemoryResult(ram)));
            rows.Add(new("Espacio para nueva instalación", system is null ? "Unidad de sistema no disponible" : $"{system.Root}: {system.FreeBytes / 1e9:N1} GB libres", "100 GB publicados", system is null ? "No verificado" : system.FreeBytes >= 100_000_000_000L ? "Alcanza espacio publicado; revisar margen para Windows" : "Espacio libre inferior al publicado para instalación nueva"));
            rows.Add(new("Otros requisitos", "No medidos", "DirectX 12; conexión de 512 kbps", "Comprobar por separado"));
        }
        else
        {
            rows.Add(new("RAM instalada", ram is ulong kb ? $"{kb / 1048576d:N2} GiB" : "No disponible", "La memoria asignada al cliente no equivale a RAM mínima del sistema", "Sin umbral total verificado"));
            rows.Add(new("Java / cliente", "No inspeccionado", "Java 17+ para cliente portable; instalador oficial recomendado", "Comprobar runtime incluido"));
        }
        return rows.ToArray();
    }
}
