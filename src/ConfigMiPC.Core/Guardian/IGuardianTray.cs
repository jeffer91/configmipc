namespace ConfigMiPC.Modules;

internal interface IGuardianTray : IDisposable
{
    void Start(Action open, Action togglePause, Action disable);
    void Notify(string title, string body);
}
