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
        icon = new Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Shield, Text = "ConfigMiPC cuida tu PC", Visible = true };
        openPage = open;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir ConfigMiPC", null, (_, _) => Safe(() => open(null)));
        menu.Items.Add("Pausar / reanudar", null, (_, _) => Safe(togglePause));
        menu.Items.Add("Dejar de cuidar mi PC", null, (_, _) => Safe(disable));
        icon.ContextMenuStrip = menu;
        icon.DoubleClick += (_, _) => Safe(() => open(null));
        icon.BalloonTipClicked += (_, _) => Safe(() => openPage?.Invoke(noticePage));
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
