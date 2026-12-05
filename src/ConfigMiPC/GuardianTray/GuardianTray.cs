using Forms = System.Windows.Forms;
namespace ConfigMiPC.Modules;

// UI-only adapter. GuardianHost still owns the lifecycle and cycle scheduling.
internal sealed class GuardianTray : IDisposable
{
    private Forms.NotifyIcon? icon;

    internal void Start(Action open, Action togglePause, Action disable)
    {
        icon = new Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Shield, Text = "ConfigMiPC Guardian", Visible = true };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir ConfigMiPC", null, (_, _) => Safe(open));
        menu.Items.Add("Pausar / reanudar", null, (_, _) => Safe(togglePause));
        menu.Items.Add("Desactivar Guardian", null, (_, _) => Safe(disable));
        icon.ContextMenuStrip = menu;
        icon.DoubleClick += (_, _) => Safe(open);
    }

    private void Safe(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) { Notify("Guardian", ex.Message); }
    }

    internal void Notify(string title, string body)
    {
        try
        {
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
