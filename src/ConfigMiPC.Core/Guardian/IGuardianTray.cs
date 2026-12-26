namespace ConfigMiPC.Modules;

internal interface IGuardianTray : IDisposable
{
    void Start(Action<string?> open, Action togglePause, Action disable);
    // Al pulsar el aviso se abre la pantalla indicada; sin pantalla, Inicio.
    void Status(CareLevel level, string text);
    void Notify(string title, string body, string? page = null);
}
