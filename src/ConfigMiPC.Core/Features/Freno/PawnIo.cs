using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
namespace ConfigMiPC.Modules;

// PawnIO: controlador gratuito y firmado. Solo hace lo que permiten sus módulos oficiales, que él mismo comprueba.
// Se baja siempre el último módulo de Intel: si algún día permite este interruptor, la app lo aprovecha sin cambios.
internal sealed class PawnIo : IBrakeWay
{
    internal const string Setup = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe",
        SetupHash = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032", Modules = "https://github.com/namazso/PawnIO.Modules/releases/";
    private const ulong Switch = 0x1FC;
    private static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PawnIO");
    private readonly DirectoryInfo folder = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", "ConfigMiPC-" + Guid.NewGuid().ToString("N")));
    private nint library, handle;
    private ulong? original;
    private bool installed, keep;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int OpenCall(out nint handle);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int LoadCall(nint handle, byte[] blob, nuint size);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int ExecuteCall(nint handle, [MarshalAs(UnmanagedType.LPStr)] string name, ulong[] input, nuint inputs, ulong[] output, nuint outputs, out nuint returned);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CloseCall(nint handle);

    public string Name => "PawnIO";
    public bool Installed => installed;
    public void Keep() => keep = true;
    internal int LastCode { get; private set; }

    public string? Release(CancellationToken token)
    {
        if (handle == 0 && Open(token) is { } failed)
            return failed;
        if (Read() is not { } value)
            return Denied();
        if ((value & 1) == 0)
            return "Ese freno no estaba puesto: la lentitud viene de otra cosa.";
        if (!Write(value & ~1ul))
            return Denied();
        original = value;
        if (Read() is { } now && (now & 1) == 0)
            return null;
        Restore();
        return "La laptop no deja cambiar ese interruptor.";
    }
    public void Restore()
    {
        if (original is not { } value)
            return;
        if (!Write(value))
            throw new IOException(Denied());
        original = null;
    }
    // 0x80070005: el módulo oficial no incluye este interruptor entre los que deja tocar.
    private string Denied() => Explain(LastCode);
    internal static string Explain(int code) => unchecked((uint)code) switch
    {
        0x80070005 => "Todavía no tiene permiso para tocar este freno.",
        0x80070032 => "Solo sirve para procesadores Intel.",
        var other => $"No pudo cambiar el freno (código {other:X8})."
    };
    private string? Open(CancellationToken token)
    {
        var dll = Path.Combine(Home, "PawnIOLib.dll");
        byte[] module;
        using (var web = new HttpClient { Timeout = TimeSpan.FromSeconds(60) })
        {
            web.DefaultRequestHeaders.UserAgent.ParseAdd("ConfigMiPC");
            try
            {
                module = Module(web, token);
                if (!File.Exists(dll))
                {
                    var bytes = web.GetByteArrayAsync(Setup, token).GetAwaiter().GetResult();
                    if (Convert.ToHexString(SHA256.HashData(bytes)) != SetupHash)
                        return "La descarga no es la oficial. No la abrí.";
                    var setup = Path.Combine(folder.FullName, "PawnIO_setup.exe");
                    File.WriteAllBytes(setup, bytes);
                    installed = true;
                    Tool.Run(setup, 90, "-install", "-silent");
                }
            }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or InvalidDataException) { return "No pude descargarlo. Revisa el internet."; }
        }
        if (!File.Exists(dll))
            return "No se pudo instalar.";
        library = NativeLibrary.Load(dll);
        LastCode = Call<OpenCall>("pawnio_open")(out handle);
        if (LastCode < 0)
        {
            handle = 0;
            return Denied();
        }
        LastCode = Call<LoadCall>("pawnio_load")(handle, module, (nuint)module.Length);
        if (LastCode >= 0)
            return null;
        var why = Denied();
        Close();
        return why;
    }
    private static byte[] Module(HttpClient web, CancellationToken token)
    {
        using var latest = web.GetAsync(Modules + "latest", HttpCompletionOption.ResponseHeadersRead, token).GetAwaiter().GetResult();
        latest.EnsureSuccessStatusCode();
        var tag = latest.RequestMessage!.RequestUri!.Segments[^1].Trim('/');
        using var zip = new ZipArchive(new MemoryStream(web.GetByteArrayAsync($"{Modules}download/{tag}/release_{tag.Replace('.', '_')}.zip", token).GetAwaiter().GetResult()));
        using var entry = (zip.Entries.FirstOrDefault(e => e.Name == "IntelMSR.bin") ?? throw new InvalidDataException("Falta el módulo de Intel.")).Open();
        using var bytes = new MemoryStream();
        entry.CopyTo(bytes);
        return bytes.ToArray();
    }
    private T Call<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));
    private ulong? Read()
    {
        var output = new ulong[1];
        LastCode = Call<ExecuteCall>("pawnio_execute")(handle, "ioctl_read_msr", [Switch], 1, output, 1, out _);
        return LastCode >= 0 ? output[0] : null;
    }
    private bool Write(ulong value)
    {
        LastCode = Call<ExecuteCall>("pawnio_execute")(handle, "ioctl_write_msr", [Switch, value], 2, [], 0, out _);
        return LastCode >= 0;
    }
    private void Close()
    {
        if (handle != 0)
            Call<CloseCall>("pawnio_close")(handle);
        handle = 0;
        if (library != 0)
            NativeLibrary.Free(library);
        library = 0;
    }
    // Quita PawnIO de este PC con su propio desinstalador.
    internal static void Uninstall()
    {
        var file = Path.Combine(Home, "uninstall.exe");
        if (File.Exists(file))
            Tool.Run(file, 90, "-uninstall", "-silent");
    }
    public void Dispose()
    {
        Close();
        if (installed && !keep)
            Uninstall();
        if (folder.Exists)
            folder.Delete(true);
    }
}
