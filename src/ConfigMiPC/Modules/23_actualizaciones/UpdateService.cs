using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record ReleaseCheck(string Tag, bool Different, string AssetName, long AssetBytes, string Digest, string Notes = "")
{
    internal string Page => "https://github.com/jeffer91/configmipc/releases/tag/" + Tag;
}
internal static class UpdateService
{
    internal static bool ValidTag(string tag) => Regex.IsMatch(tag, @"\Abuild-[0-9a-f]{40}\z");
    internal static bool ValidDigest(string digest) => Regex.IsMatch(digest, @"\Asha256:[a-fA-F0-9]{64}\z");
    private static string? InstalledCommit()
    {
        var info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        var m = Regex.Match(info, @"[+.]([a-f0-9]{40})\z");
        return m.Success ? m.Groups[1].Value : null;
    }
    internal static async Task<ReleaseCheck?> Check(CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ConfigMiPC/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        // Resolve main first: publication order can differ from commit order.
        async Task<JsonDocument?> Read(string path)
        {
            using var response = await client.GetAsync("https://api.github.com/repos/jeffer91/configmipc/" + path, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > 2000000)
                throw new IOException("Respuesta demasiado grande.");
            using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var memory = new MemoryStream();
            byte[] buffer = new byte[8192];
            int n;
            while ((n = await stream.ReadAsync(buffer, timeout.Token)) > 0)
            {
                if (memory.Length + n > 2000000)
                    throw new IOException("Respuesta demasiado grande.");
                memory.Write(buffer, 0, n);
            }
            return JsonDocument.Parse(memory.ToArray());
        }
        using var branch = await Read("branches/main");
        if (branch is null)
            return null;
        var commit = branch.RootElement.GetProperty("commit").GetProperty("sha").GetString() ?? "";
        var tag = "build-" + commit;
        if (!ValidTag(tag))
            throw new IOException("Commit no reconocido.");
        using var release = await Read("releases/tags/" + tag);
        if (release is null)
            return null;
        var root = release.RootElement;
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("tag_name").GetString() != tag)
            throw new IOException("Publicación incorrecta.");
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != "ConfigMiPC-win-x64.zip")
                continue;
            var digest = a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
            var bytes = a.GetProperty("size").GetInt64();
            if (digest is null || !ValidDigest(digest) || bytes <= 0)
                throw new IOException("Paquete sin digest verificable.");
            var notes = root.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String ? body.GetString() ?? "" : "Sin notas publicadas.";
            return new(tag, InstalledCommit() != commit, "ConfigMiPC-win-x64.zip", bytes, digest, notes.Length > 3000 ? notes[..3000] : notes);
        }
        throw new IOException("No se encontró el ZIP portable.");
    }
    internal static void Verify(string path, ReleaseCheck release, CancellationToken token)
    {
        if (!ValidTag(release.Tag) || !ValidDigest(release.Digest))
            throw new IOException("Publicación inválida.");
        BackupService.LocalPath(path);
        PreferredPaths.CheckDirectory(Path.GetDirectoryName(path)!);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length != release.AssetBytes || !string.Equals(CleanupService.Hash(input, token), release.Digest[7..], StringComparison.OrdinalIgnoreCase))
            throw new IOException("El ZIP no coincide con la publicación oficial.");
    }
}
