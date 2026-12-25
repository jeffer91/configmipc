using System.Diagnostics;
using System.IO;
using System.Security.Principal;

using ConfigMiPC.Core;

using Microsoft.Win32;
namespace ConfigMiPC.Modules;

internal sealed record GuardianSettings(bool Enabled = false, bool Paused = false, bool Notifications = true, bool StartWithWindows = false, int AlertGB = 30, int MinimumFileMB = 100, bool DailyUpdates = false);
internal sealed record GuardianAlert(DateTimeOffset Date, string Kind, string Message, string? Path = null, string? Destination = null, long Bytes = 0, DateTime? ModifiedUtc = null);
internal sealed record GuardianDisk(DateTimeOffset Date, string Root, string Serial, long FreeBytes, long TotalBytes);
internal sealed record GuardianApp(string Key, string Name, string Version, string Location, string ExecutableHint = "");
internal sealed class GuardianState
{
    public DateTimeOffset Heartbeat
    {
        get; set;
    }
    public bool NotificationPending
    {
        get; set;
    }
    public double? GuardianCpuPercent
    {
        get; set;
    }
    public double? GuardianSessionCpuPercent
    {
        get; set;
    }
    public long GuardianPeakSampledBytes
    {
        get; set;
    }
    public DateTimeOffset? GuardianSessionStarted
    {
        get; set;
    }
    public int GuardianSamples
    {
        get; set;
    }
    public GuardianModeReading[] GuardianModes { get; set; } = [];
    public double? DiskBusyPercent
    {
        get; set;
    }
    public long GuardianWorkingSetBytes
    {
        get; set;
    }
    public DateTimeOffset? LastAudit
    {
        get; set;
    }
    public DateTimeOffset? LastAnomalyAttempt
    {
        get; set;
    }
    public DateTimeOffset? LastInventory
    {
        get; set;
    }
    public DateTimeOffset? LastUpdateAttempt
    {
        get; set;
    }
    public string UpdateReviewStatus { get; set; } = "Sin consultar";
    public PackageRow[] AvailableUpdates { get; set; } = [];
    public string Status { get; set; } = "Sin iniciar";
    public string Error { get; set; } = "";
    public string SpaceLevel { get; set; } = "Sin medir";
    public GuardianDisk[] Disks { get; set; } = [];
    public GuardianAlert[] Alerts { get; set; } = [];
    public GuardianApp[]? Apps
    {
        get; set;
    }
    public UsageObservation[] Usage { get; set; } = [];
    public HabitSample[] Habits { get; set; } = [];
    public AuditItem[]? Files
    {
        get; set;
    }
    public string[] Roots { get; set; } = [];
    public long? AuditedBytes
    {
        get; set;
    }
    public bool AuditPartial
    {
        get; set;
    }
    public KeyValuePair<string, DateTimeOffset>[] PendingEvents { get; set; } = [];
    public string[]? LastAuditRoots
    {
        get; set;
    }
    public string? DownloadPath
    {
        get; set;
    }
    public Dictionary<string, string>? KnownPaths
    {
        get; set;
    }
    public string? NpmCache
    {
        get; set;
    }
    public string? PipCache
    {
        get; set;
    }
    public Dictionary<string, string?>? CacheVariables
    {
        get; set;
    }
    public DateTimeOffset? LastWeeklyReview
    {
        get; set;
    }
    public DateTimeOffset? LastMonthlyReview
    {
        get; set;
    }
    public bool PathsInitialized
    {
        get; set;
    }
    public bool IsRecent => Heartbeat > DateTimeOffset.Now.AddMinutes(-2);
}
internal static class GuardianStore
{
    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConfigMiPC");
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "ConfigMiPC.Guardian";
    internal static GuardianSettings Settings() => LocalDatabase.Default.Read<GuardianSettings>("guardian-settings", Path.Combine(Folder, "guardian-settings.json")) ?? new();
    internal static GuardianState State() => LocalDatabase.Default.Read<GuardianState>("guardian-state", Path.Combine(Folder, "guardian-state.json")) ?? new();
    internal static void SaveState(GuardianState s) => LocalDatabase.Default.Write("guardian-state", s);
    internal static void SaveSettings(GuardianSettings s) => LocalDatabase.Default.Write("guardian-settings", s);
    internal static string Executable()
    {
        if (BuildChannel.IsDevelopment)
            throw new InvalidOperationException(BuildChannel.GuardianMessage);
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Ejecutable no disponible.");
        if (!string.Equals(Path.GetFileName(exe), "ConfigMiPC.exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe))
            throw new InvalidOperationException("Abre ConfigMiPC.exe publicado para habilitar Guardian.");
        return exe;
    }
    internal static void Launch(bool background, string? page = null)
    {
        if (background && Settings().StartWithWindows)
        {
            if (!TaskExists())
                throw new IOException("No se confirmó la tarea autorizada de Guardian. Revisa sus ajustes de inicio.");
            dynamic service = Scheduler();
            dynamic task = service.GetFolder("\\").GetTask(TaskName);
            task.Run(null);
            return;
        }
        var psi = new ProcessStartInfo(Executable()) { UseShellExecute = false };
        var bundle = Environment.GetEnvironmentVariable("DOTNET_BUNDLE_EXTRACT_BASE_DIR");
        if (!string.IsNullOrWhiteSpace(bundle))
            psi.Environment["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = bundle;
        if (background)
            psi.ArgumentList.Add("--guardian");
        else if (page is not null)
            psi.ArgumentList.Add("--open=" + page);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("No se pudo iniciar ConfigMiPC.");
    }
    private static string TaskName => "ConfigMiPC.Guardian." + (WindowsIdentity.GetCurrent().User?.Value ?? throw new InvalidOperationException("Cuenta no identificada."));
    private static dynamic Scheduler()
    {
        var type = Type.GetTypeFromProgID("Schedule.Service") ?? throw new IOException("Programador de tareas no disponible.");
        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();
        return service;
    }
    private static bool TaskExists()
    {
        try
        {
            dynamic service = Scheduler();
            dynamic task = service.GetFolder("\\").GetTask(TaskName);
            return task.Enabled && string.Equals((string)task.Definition.Actions.Item(1).Path, Executable(), StringComparison.OrdinalIgnoreCase) && string.Equals((string)task.Definition.Actions.Item(1).Arguments, "--guardian", StringComparison.Ordinal);
        }
        catch { return false; }
    }
    private static void RegisterTask()
    {
        dynamic service = Scheduler();
        dynamic folder = service.GetFolder("\\");
        dynamic definition = service.NewTask(0);
        string sid = WindowsIdentity.GetCurrent().User!.Value;
        definition.RegistrationInfo.Description = "Guardian de ConfigMiPC: inicio y recuperación autorizados.";
        definition.Principal.UserId = sid;
        definition.Principal.LogonType = 3;
        definition.Principal.RunLevel = 0;
        definition.Settings.Enabled = true;
        definition.Settings.StartWhenAvailable = true;
        definition.Settings.DisallowStartIfOnBatteries = false;
        definition.Settings.StopIfGoingOnBatteries = false;
        definition.Settings.ExecutionTimeLimit = "PT0S";
        definition.Settings.MultipleInstances = 2;
        definition.Settings.RestartInterval = "PT1M";
        definition.Settings.RestartCount = 3;
        dynamic trigger = definition.Triggers.Create(9);
        trigger.UserId = sid;
        trigger.Enabled = true;
        dynamic action = definition.Actions.Create(0);
        action.Path = Executable();
        action.Arguments = "--guardian";
        action.WorkingDirectory = Path.GetDirectoryName(Executable());
        folder.RegisterTaskDefinition(TaskName, definition, 6, sid, null, 3, null);
        if (!TaskExists())
            throw new IOException("No se confirmó la tarea de Guardian.");
    }
    private static void RemoveTask()
    {
        dynamic service = Scheduler();
        dynamic folder = service.GetFolder("\\");
        try
        {
            folder.DeleteTask(TaskName, 0);
        }
        catch (System.Runtime.InteropServices.COMException ex) when (unchecked((uint)ex.HResult) == 0x80070002) { }
    }
    internal static bool HasStartup()
    {
        if (TaskExists())
            return true;
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunName) is string value && string.Equals(value, $"\"{Executable()}\" --guardian", StringComparison.OrdinalIgnoreCase);
    }
    internal static void SetStartup(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey) ?? throw new InvalidOperationException("No se pudo acceder al inicio del usuario.");
        if (enabled)
            RegisterTask();
        else
            RemoveTask();
        key.DeleteValue(RunName, false);
    }
    internal static void Enable()
    {
        Executable();
        SetStartup(true);
        SaveSettings(Settings() with
        {
            Enabled = true,
            Paused = false,
            StartWithWindows = true
        });
        Launch(true);
    }
    // Actualizar necesita cerrar el vigilante un momento. Queda anotado para volver a abrirlo aunque algo falle.
    private const string ResumeKey = "guardian-resume";
    internal static void StopForUpdate()
    {
        LocalDatabase.Default.Write(ResumeKey, true);
        SaveSettings(Settings() with
        {
            Enabled = false
        });
    }
    internal static bool ResumeAfterUpdate()
    {
        if (!LocalDatabase.Default.Read<bool>(ResumeKey))
            return false;
        SaveSettings(Settings() with
        {
            Enabled = true
        });
        LocalDatabase.Default.Write(ResumeKey, false);
        return true;
    }
    internal static bool RunningElsewhere()
    {
        var found = false;
        foreach (var p in Process.GetProcessesByName("ConfigMiPC"))
        {
            using (p)
                found |= p.Id != Environment.ProcessId;
        }
        return found;
    }
    internal static void Disable()
    {
        if (GamingTuning.Pending() is { AutoRestore: true })
            throw new InvalidOperationException("Restaura primero los ajustes Gaming pendientes; Guardian tiene autorizada su recuperación automática.");
        GameBoostRuntime.RestoreNow();
        LocalDatabase.Default.Write(ResumeKey, false);
        var s = Settings();
        SaveSettings(s with
        {
            Enabled = false,
            Paused = false,
            StartWithWindows = false
        });
        SetStartup(false);
    }
}
