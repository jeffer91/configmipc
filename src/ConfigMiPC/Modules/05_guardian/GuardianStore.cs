using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record GuardianSettings(bool Enabled = false, bool Paused = false, bool Notifications = true, bool StartWithWindows = false, int AlertGB = 30, int MinimumFileMB = 100);
internal sealed record GuardianAlert(DateTimeOffset Date, string Kind, string Message, string? Path = null, string? Destination = null, long Bytes = 0);
internal sealed record GuardianDisk(DateTimeOffset Date, string Root, string Serial, long FreeBytes, long TotalBytes);
internal sealed record GuardianApp(string Key, string Name, string Version, string Location);
internal sealed class GuardianState
{
    public DateTimeOffset Heartbeat { get; set; }
    public bool NotificationPending { get; set; }
    public double? GuardianCpuPercent { get; set; }
    public long GuardianWorkingSetBytes { get; set; }
    public DateTimeOffset? LastAudit { get; set; }
    public DateTimeOffset? LastInventory { get; set; }
    public string Status { get; set; } = "Sin iniciar";
    public string Error { get; set; } = "";
    public string SpaceLevel { get; set; } = "Sin medir";
    public GuardianDisk[] Disks { get; set; } = [];
    public GuardianAlert[] Alerts { get; set; } = [];
    public GuardianApp[]? Apps { get; set; }
    public AuditItem[]? Files { get; set; }
    public string[] Roots { get; set; } = [];
    public long? AuditedBytes { get; set; }
    public bool AuditPartial { get; set; }
    public KeyValuePair<string,DateTimeOffset>[] PendingEvents { get; set; } = [];
    public string[]? LastAuditRoots { get; set; }
    public string? DownloadPath { get; set; }
    public Dictionary<string,string>? KnownPaths { get; set; }
    public string? NpmCache { get; set; }
    public string? PipCache { get; set; }
    public DateTimeOffset? LastWeeklyReview { get; set; }
    public DateTimeOffset? LastMonthlyReview { get; set; }
    public bool PathsInitialized { get; set; }
    public bool IsRecent => Heartbeat > DateTimeOffset.Now.AddMinutes(-2);
}
internal static class GuardianStore
{
    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ConfigMiPC");
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "ConfigMiPC.Guardian";
    internal static GuardianSettings Settings() => LocalDatabase.Default.Read<GuardianSettings>("guardian-settings",Path.Combine(Folder,"guardian-settings.json")) ?? new();
    internal static GuardianState State() => LocalDatabase.Default.Read<GuardianState>("guardian-state",Path.Combine(Folder,"guardian-state.json")) ?? new();
    internal static void SaveState(GuardianState s) => LocalDatabase.Default.Write("guardian-state",s);
    internal static void SaveSettings(GuardianSettings s) => LocalDatabase.Default.Write("guardian-settings",s);
    internal static string Executable()
    {
        var exe=Environment.ProcessPath ?? throw new InvalidOperationException("Ejecutable no disponible.");
        if(!string.Equals(Path.GetFileName(exe),"ConfigMiPC.exe",StringComparison.OrdinalIgnoreCase) || !File.Exists(exe))
            throw new InvalidOperationException("Abre ConfigMiPC.exe publicado para habilitar Guardian.");
        return exe;
    }
    internal static void Launch(bool background)
    {
        var psi=new ProcessStartInfo(Executable()) { UseShellExecute=false };
        var bundle=Environment.GetEnvironmentVariable("DOTNET_BUNDLE_EXTRACT_BASE_DIR");
        if(!string.IsNullOrWhiteSpace(bundle))psi.Environment["DOTNET_BUNDLE_EXTRACT_BASE_DIR"]=bundle;
        if(background) psi.ArgumentList.Add("--guardian");
        using var process=Process.Start(psi) ?? throw new InvalidOperationException("No se pudo iniciar ConfigMiPC.");
    }
    internal static bool HasStartup()
    {
        using var key=Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunName) is string value && string.Equals(value,$"\"{Executable()}\" --guardian",StringComparison.OrdinalIgnoreCase);
    }
    internal static void SetStartup(bool enabled)
    {
        using var key=Registry.CurrentUser.CreateSubKey(RunKey) ?? throw new InvalidOperationException("No se pudo acceder al inicio del usuario.");
        if(enabled) key.SetValue(RunName,$"\"{Executable()}\" --guardian",RegistryValueKind.String);
        else key.DeleteValue(RunName,false);
    }
    internal static void Disable()
    {
        var s=Settings();
        SaveSettings(s with { Enabled=false, Paused=false, StartWithWindows=false });
        SetStartup(false);
    }
}
