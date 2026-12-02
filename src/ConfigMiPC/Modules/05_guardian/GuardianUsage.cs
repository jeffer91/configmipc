using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
namespace ConfigMiPC.Modules;
internal sealed record UsageObservation(string Key,DateTimeOffset LastSeen);
internal static class GuardianUsage
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    internal static string? Match(string executable,IEnumerable<GuardianApp> apps)
    {
        if(!Path.IsPathFullyQualified(executable))return null;
        var matches=new List<string>();
        foreach(var app in apps)
        {
            try
            {
                if(string.IsNullOrWhiteSpace(app.Location)||!Path.IsPathFullyQualified(app.Location))continue;
                var root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(app.Location));
                if(string.Equals(root,Path.GetPathRoot(root),StringComparison.OrdinalIgnoreCase))continue;
                var parent=Path.GetDirectoryName(executable);
                // Only direct children of a uniquely declared install directory; no guesses from names.
                if(string.Equals(parent,root,StringComparison.OrdinalIgnoreCase))matches.Add(app.Key);
            }
            catch(ArgumentException){}
        }
        return matches.Count==1?matches[0]:null;
    }
    internal static string? Observe(GuardianApp[]? apps)
    {
        if(apps is null||apps.Length==0)return null;
        try
        {
            var window=GetForegroundWindow();if(window==IntPtr.Zero)return null;
            GetWindowThreadProcessId(window,out var pid);
            if(pid==0||pid==Environment.ProcessId)return null;
            using var process=Process.GetProcessById((int)pid);
            var path=process.MainModule?.FileName;
            return path is null?null:Match(path,apps);
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){return null;}
    }
    internal static string ReviewLevel(DateTimeOffset lastSeen,DateTimeOffset now)
    {
        var days=(now-lastSeen).TotalDays;
        return days>=90?"Revisar posible desinstalación":days>=60?"Revisar uso":days>=30?"Sin uso observado reciente":"Uso reciente";
    }
}
