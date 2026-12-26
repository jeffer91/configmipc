using Forms = System.Windows.Forms;
namespace ConfigMiPC.Modules;

// UI-only adapter. GuardianEngine owns the lifecycle and cycle scheduling.
internal sealed class GuardianTray : IGuardianTray
{
    private Forms.NotifyIcon? icon;
    private Action<string?>? openPage;
    private string? noticePage;

    public void Start(Action<string?> open, Action togglePause, Action disable)
    {
        icon = new Forms.NotifyIcon { Icon = Draw(CareLevel.Good), Text = "ConfigMiPC cuida tu PC", Visible = true };
        openPage = open;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir ConfigMiPC", null, (_, _) => Safe(() => open(null)));
        menu.Items.Add("Pausar / reanudar", null, (_, _) => Safe(togglePause));
        menu.Items.Add("Dejar de cuidar mi PC", null, (_, _) => Safe(disable));
        icon.ContextMenuStrip = menu;
        icon.DoubleClick += (_, _) => Safe(() => open(null));
        icon.BalloonTipClicked += (_, _) => Safe(() => openPage?.Invoke(noticePage));
    }

    // El velocímetro de la app con un punto: verde, amarillo o rojo.
    private static System.Drawing.Icon Draw(CareLevel level)
    {
        using var stream = typeof(GuardianTray).Assembly.GetManifestResourceStream("ConfigMiPC.icono.ico");
        if (stream is null)
            return System.Drawing.SystemIcons.Shield;
        using var icon = new System.Drawing.Icon(stream, 32, 32);
        using var image = icon.ToBitmap();
        using (var canvas = System.Drawing.Graphics.FromImage(image))
        {
            canvas.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            canvas.FillEllipse(System.Drawing.Brushes.White, 17, 17, 15, 15);
            using var fill = new System.Drawing.SolidBrush(level switch { CareLevel.Good => System.Drawing.Color.FromArgb(22, 163, 74), CareLevel.Notice => System.Drawing.Color.FromArgb(234, 179, 8), _ => System.Drawing.Color.FromArgb(220, 38, 38) });
            canvas.FillEllipse(fill, 19, 19, 11, 11);
        }
        var handle = image.GetHicon();
        try
        {
            using var drawn = System.Drawing.Icon.FromHandle(handle);
            return (System.Drawing.Icon)drawn.Clone();
        }
        finally { DestroyIcon(handle); }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);

    public void Status(CareLevel level, string text)
    {
        try
        {
            if (icon is null)
                return;
            var old = icon.Icon;
            icon.Icon = Draw(level);
            icon.Text = ("ConfigMiPC · " + text) is { Length: > 63 } wide ? wide[..63] : "ConfigMiPC · " + text;
            old?.Dispose();
        }
        catch (Exception ex) { System.Diagnostics.Trace.WriteLine("Icono: " + ex.Message); }
    }
    private void Safe(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) { Notify("ConfigMiPC", ex.Message); }
    }

    public void Notify(string title, string body, string? page = null)
    {
        try
        {
            noticePage = page;
            icon?.ShowBalloonTip(5000, title, body, Forms.ToolTipIcon.Info);
        }
        catch { }
    }

    public void Dispose()
    {
        if (icon is not null)
        {
            icon.Visible = false;
            icon.ContextMenuStrip?.Dispose();
            icon.Dispose();
        }
    }
}
