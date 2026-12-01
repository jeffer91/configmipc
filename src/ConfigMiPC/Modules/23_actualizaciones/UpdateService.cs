using System.IO;
using ConfigMiPC.Core;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
namespace ConfigMiPC.Modules;
internal sealed record ReleaseCheck(string Tag,Version Version,bool Newer,string? AssetName,long AssetBytes,string? Digest)
{
    internal string Page=>"https://github.com/jeffer91/configmipc/releases";
}
internal static class UpdateService
{
    internal static async Task<ReleaseCheck?> Check(CancellationToken token)
    {
        using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(30)};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ConfigMiPC/1.0.0-rc.1");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response=await client.GetAsync("https://api.github.com/repos/jeffer91/configmipc/releases/latest",HttpCompletionOption.ResponseHeadersRead,token);
        if(response.StatusCode==HttpStatusCode.NotFound)return null;
        response.EnsureSuccessStatusCode();
        if(response.Content.Headers.ContentLength is >2000000)throw new IOException("Respuesta demasiado grande.");
        using var stream=await response.Content.ReadAsStreamAsync(token);using var memory=new MemoryStream();
        byte[] buffer=new byte[8192];int n;
        while((n=await stream.ReadAsync(buffer,token))>0){if(memory.Length+n>2000000)throw new IOException("Respuesta demasiado grande.");memory.Write(buffer,0,n);}
        using var doc=JsonDocument.Parse(memory.ToArray());var root=doc.RootElement;
        if(root.GetProperty("draft").GetBoolean()||root.GetProperty("prerelease").GetBoolean())throw new IOException("Publicación no estable.");
        var tag=root.GetProperty("tag_name").GetString()??"";
        if(!Version.TryParse(tag.TrimStart('v','V'),out var version))throw new IOException("Etiqueta de versión no compatible.");
        var installed=Assembly.GetExecutingAssembly().GetName().Version??new Version(0,0);
        var normalized=new Version(version.Major,version.Minor,Math.Max(0,version.Build),Math.Max(0,version.Revision));
        string? asset=null,digest=null;long bytes=0;
        foreach(var a in root.GetProperty("assets").EnumerateArray())
        {
            if(a.GetProperty("name").GetString()!="ConfigMiPC.exe")continue;
            asset="ConfigMiPC.exe";bytes=a.GetProperty("size").GetInt64();
            digest=a.TryGetProperty("digest",out var d)&&d.ValueKind==JsonValueKind.String?d.GetString():null;break;
        }
        return new(tag,normalized,normalized>=installed,asset,bytes,digest);
    }
    internal static void Verify(string path,ReleaseCheck release,CancellationToken token)
    {
        if(release.AssetName is null||release.Digest is null||!release.Digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)||release.Digest.Length!=71)throw new IOException("La publicación no proporciona SHA-256 verificable del ejecutable.");
        BackupService.LocalPath(path);PreferredPaths.CheckDirectory(Path.GetDirectoryName(path)!);
        // Downloaded executable may carry Mark of the Web: read only, never execute or remove its streams.
        using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(input.Length!=release.AssetBytes||!string.Equals(CleanupService.Hash(input,token),release.Digest[7..],StringComparison.OrdinalIgnoreCase))throw new IOException("El archivo no coincide con la publicación oficial.");
    }
}
