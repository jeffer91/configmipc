using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record GameBoostState(string Game, DateTimeOffset Date, string Kind, Guid Before, Guid After);
internal enum GameBoostEvent { None, Started, Ended }
internal enum GameBoostCheck { Ready, CanRaise, NoPower, Blocked }

// Modo juego: sube la energía al abrir un juego y la deja como estaba al cerrarlo.
// Solo usa ajustes de energía de Windows con corriente; no toca el proceso del juego.
internal sealed class GameBoost(IPowerPlatform power, IOptimizationStore store, Func<string?> game, Func<bool> blocked, Func<DateTimeOffset>? clock = null)
{
    internal const string EnabledKey = "game-boost-enabled", StateKey = "game-boost-state";
    private const string Plan = "plan", Mode = "modo", Nothing = "nada";
    private int absent;
    private bool? lastAc;
    internal bool Enabled => store.Read<bool>(EnabledKey);
    internal void SetEnabled(bool value) => store.Write(EnabledKey, value);
    internal GameBoostState? State() => store.Read<GameBoostState>(StateKey);
    internal bool Raised => State() is { Kind: not Nothing };
    private void Save(GameBoostState? state) => store.Write(StateKey, state);

    // Solo lectura: si el juego ya tiene la energía o se le puede dar.
    internal GameBoostCheck Check() => Raised ? GameBoostCheck.Ready : power.OnAcPower() != true ? GameBoostCheck.NoPower :
        blocked() ? GameBoostCheck.Blocked : Choose() is null ? GameBoostCheck.Ready : GameBoostCheck.CanRaise;
    // Pedido por el usuario con el juego ya abierto: activa el modo juego y sube la energía ahora.
    internal bool RaiseNow()
    {
        if (game() is not { } running)
            return false;
        SetEnabled(true);
        var state = State();
        if (state is null)
        {
            state = new(running, (clock ?? (() => DateTimeOffset.Now))(), Nothing, Guid.Empty, Guid.Empty);
            Save(state);
        }
        if (state.Kind == Nothing)
            Raise(state, power.OnAcPower());
        return Raised;
    }
    internal GameBoostEvent Tick(bool allowStart = true)
    {
        var state = State();
        var running = game();
        var ac = power.OnAcPower();
        var plugged = lastAc == false && ac == true;
        lastAc = ac;
        if (state is null)
        {
            absent = 0;
            if (running is null || !allowStart || !Enabled)
                return GameBoostEvent.None;
            state = new(running, (clock ?? (() => DateTimeOffset.Now))(), Nothing, Guid.Empty, Guid.Empty);
            Save(state);
            Raise(state, ac);
            return GameBoostEvent.Started;
        }
        if (running is null)
        {
            // Dos ausencias seguidas: algunos juegos se reinician al arrancar.
            if (++absent < 2)
                return GameBoostEvent.None;
            return Restore() ? GameBoostEvent.Ended : GameBoostEvent.None;
        }
        absent = 0;
        if (ac == false && state.Kind != Nothing)
        {
            if (Lower(state))
                Save(state with { Kind = Nothing });
        }
        else if (plugged && state.Kind == Nothing && Enabled)
            Raise(state, ac);
        return GameBoostEvent.None;
    }
    // Devuelve la energía anterior. Si no se confirma, conserva el registro para reintentar.
    internal bool Restore()
    {
        if (State() is not { } state)
            return true;
        if (!Lower(state))
            return false;
        Save(null);
        absent = 0;
        return true;
    }
    private void Raise(GameBoostState state, bool? ac)
    {
        if (ac != true || blocked() || Choose() is not { } change)
            return;
        // El valor anterior queda guardado antes de cambiar nada.
        var raised = state with { Kind = change.Kind, Before = change.Before, After = change.After };
        Save(raised);
        if (Write(change.Kind, change.After) && Read(change.Kind) == change.After)
        {
            store.History("Modo juego", GameList.Display(state.Game) + ": energía al máximo mientras juegas.");
            return;
        }
        if (Lower(raised))
            Save(state);
    }
    private (string Kind, Guid Before, Guid After)? Choose()
    {
        if (power.ActivePlan() is not Guid plan)
            return null;
        // Un plan del fabricante o personalizado no se reemplaza.
        if ((plan == PowerIds.Balanced || plan == PowerIds.PowerSaver) && power.PlanExists(PowerIds.HighPerformance))
            return (Plan, plan, PowerIds.HighPerformance);
        if (plan == PowerIds.Balanced && power.PowerMode() is Guid mode && mode != PowerIds.ModeBestPerformance)
            return (Mode, mode, PowerIds.ModeBestPerformance);
        return null;
    }
    private bool Lower(GameBoostState state)
    {
        // Si alguien lo cambió durante el juego, se respeta ese cambio.
        if (state.Kind == Nothing || Read(state.Kind) != state.After)
            return true;
        if (state.Kind == Plan && !power.PlanExists(state.Before))
            return true;
        if (!Write(state.Kind, state.Before) || Read(state.Kind) != state.Before)
            return false;
        store.History("Modo juego", GameList.Display(state.Game) + ": energía como estaba antes.");
        return true;
    }
    private Guid? Read(string kind) => kind == Plan ? power.ActivePlan() : power.PowerMode();
    private bool Write(string kind, Guid value) => (kind == Plan ? power.SetActivePlan(value) : power.SetPowerMode(value)) == 0;
}

internal static class GameBoostRuntime
{
    internal static GameBoost Default { get; } = new(WindowsPowerPlatform.Instance, new LocalOptimizationStore(LocalDatabase.Default, true), GameList.Running,
        () => GamingTuning.Pending() is not null || ProfileService.Load().BeforePlan is not null);
    // La ventana y el vigilante pueden estar abiertos a la vez: solo uno actúa en cada momento.
    private static T? Exclusive<T>(Func<T> action, int wait)
    {
        using var mutex = new Mutex(false, @"Local\ConfigMiPC.GameBoost");
        bool owns;
        try
        {
            owns = mutex.WaitOne(wait);
        }
        catch (AbandonedMutexException) { owns = true; }
        if (!owns)
            return default;
        try
        {
            return action();
        }
        finally { mutex.ReleaseMutex(); }
    }
    internal static GameBoostEvent Tick(bool allowStart = true) => Exclusive(() =>
    {
        var change = Default.Tick(allowStart);
        if (change == GameBoostEvent.Started)
            CleanPlay.Start();
        // También si el juego terminó con la app cerrada.
        else if (change == GameBoostEvent.Ended || CleanPlay.Waiting && Default.State() is null && GameList.Running() is null)
            CleanPlay.End();
        return change;
    }, 0);
    internal static bool RaiseNow() => Exclusive(Default.RaiseNow, 5000);
    internal static void RestoreNow()
    {
        if (!Exclusive(Default.Restore, 5000))
            throw new InvalidOperationException("No se pudo devolver la energía anterior del modo juego. Inténtalo de nuevo.");
    }
}
