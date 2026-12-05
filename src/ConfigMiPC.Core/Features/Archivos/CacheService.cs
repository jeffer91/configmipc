using System.IO;
using System.Text.Json;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal static class CacheService
{
    internal static readonly string[] Tools = ["npm", "pip", "uv", "nuget-http", "nuget-scratch"];
    internal static string Variable(string tool) => tool switch { "npm" => "NPM_CONFIG_CACHE", "pip" => "PIP_CACHE_DIR", "uv" => "UV_CACHE_DIR", "nuget-http" => "NUGET_HTTP_CACHE_PATH", "nuget-scratch" => "NUGET_SCRATCH", _ => throw new ArgumentException("Caché no compatible.") };
    internal static bool SupportedVariable(string? variable) => Tools.Any(t => Variable(t) == variable);
    internal static string Relative(string tool)
    {
        _ = Variable(tool);
        return tool == "nuget-scratch" ? Path.Combine("Temporales", "NuGet") : Path.Combine("Cache", tool.ToUpperInvariant());
    }
    internal static string VerifyCommand(string tool) => tool switch
    {
        "npm" => "npm config get cache",
        "pip" => "python -m pip cache dir",
        "uv" => "uv cache dir",
        "nuget-http" => "dotnet nuget locals http-cache --list",
        "nuget-scratch" => "dotnet nuget locals temp --list",
        _ => throw new ArgumentException("Herramienta no compatible.")
    };
    internal static string? Current(string tool) => Environment.GetEnvironmentVariable(Variable(tool), EnvironmentVariableTarget.User);
    internal static string Destination(string tool)
    {
        _ = Variable(tool);
        return Path.Combine(PreferredPaths.Target().Root, Relative(tool));
    }
    internal static string[] ConfigureAll(CancellationToken token, IProgress<(int Done, int Total, string Stage)>? progress = null)
    {
        var results = new List<string>();
        foreach (var tool in new[] { "npm", "pip" })
        {
            token.ThrowIfCancellationRequested();
            progress?.Report((results.Count, 2, tool));
            try
            {
                var dest = Destination(tool);
                if (!string.Equals(Current(tool), dest, StringComparison.OrdinalIgnoreCase))
                    Configure(tool, dest);
                else
                    PreferredPaths.CheckDirectory(dest);
                results.Add(tool + ": variable y carpeta verificadas; uso real por comprobar");
            }
            catch (Exception ex) { results.Add(tool + ": revisar — " + ex.Message); }
            progress?.Report((results.Count, 2, tool));
        }
        return results.ToArray();
    }
    internal static void Configure(string tool, string expected)
    {
        if (GamingSession.KnownGameOrRecordingRunning())
            throw new IOException("Cambio aplazado durante juego o grabación.");
        var target = PreferredPaths.Target();
        var volume = MigrationNative.VolumeId(target.Root);
        var dest = Path.Combine(target.Root, Relative(tool));
        if (!string.Equals(dest, expected, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Destino cambiado.");
        PreferredPaths.EnsureSafeDirectory(dest, target);
        var variable = Variable(tool);
        var old = Current(tool);
        if (string.Equals(old, dest, StringComparison.OrdinalIgnoreCase))
        {
            DestinationVerification.Remember("cache:" + tool, dest);
            return;
        }
        if (GamingSession.KnownGameOrRecordingRunning())
            throw new IOException("Cambio aplazado durante juego o grabación.");
        var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConfigMiPC", "cache-history");
        Directory.CreateDirectory(local);
        var record = Path.Combine(local, Guid.NewGuid().ToString("N") + ".json");
        void Save(string state)
        {
            var temp = record + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, new
                    {
                        Variable = variable,
                        Old = old,
                        New = dest,
                        Date = DateTimeOffset.Now,
                        Volume = volume,
                        State = state
                    });
                    stream.Flush(true);
                }
                File.Move(temp, record, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        Save("Cambio solicitado");
        var current = PreferredPaths.Target();
        PreferredPaths.CheckDirectory(dest);
        if (current.Root != target.Root || MigrationNative.VolumeId(target.Root) != volume || Current(tool) != old || GamingSession.KnownGameOrRecordingRunning())
            throw new IOException("Cambió la unidad, variable o actividad; no se aplicó el ajuste.");
        Environment.SetEnvironmentVariable(variable, dest, EnvironmentVariableTarget.User);
        if (Current(tool) != dest)
            throw new IOException("No se verificó la variable de usuario.");
        Save("Variable verificada; uso por herramienta pendiente");
        DestinationVerification.Remember("cache:" + tool, dest);
    }
}
