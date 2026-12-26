namespace ConfigMiPC.Modules;

// Una medida durante la partida. Lo que no se pudo leer queda vacío: nunca cuenta como cero.
internal sealed record MatchSample(DateTimeOffset At, bool Front = false, double? Performance = null, double? Megahertz = null, double? Load = null, double? Confirmed = null,
    GraphicsUse Graphics = GraphicsUse.Unknown, double? GpuUse = null, double? GpuHeat = null, bool GpuHot = false, bool GpuPower = false, double? VideoUsed = null, double? VideoTotal = null,
    double? Memory = null, bool? Plugged = null, double? Watts = null, string? Program = null, double ProgramUse = 0, string? Disk = null, double? DiskBusy = null, double? DiskDelay = null,
    double? Ping = null, bool? Lost = null);
internal sealed record MatchReport(string Game, DateTimeOffset Started, DateTimeOffset Ended, Diagnosis[] Problems, string Numbers, bool Draining = false, double? BrakedAt = null, bool Seen = false)
{
    // Con menos no se puede afirmar nada.
    internal const int Minimum = 5;
    internal string Title => Problems.Length == 0 ? "Tu PC rindió bien" : "Esto te frenó jugando";
    internal string Duration => Length(Ended - Started);
    internal static string Length(TimeSpan time) => time.TotalMinutes < 60 ? $"{Math.Max(1, (int)time.TotalMinutes)} min" : $"{(int)time.TotalHours} h" + (time.Minutes > 0 ? $" {time.Minutes} min" : "");

    // Convierte las medidas en lo que frenó el juego: tres cosas como máximo, de más a menos importante.
    internal static MatchReport? Build(string game, IReadOnlyList<MatchSample> all, Func<BrakeFacts, BrakeFacts>? complete = null, bool development = false)
    {
        if (all.Count < Minimum)
            return null;
        // Mejor las medidas con el juego en pantalla: minimizado trabaja menos.
        var front = all.Where(s => s.Front).ToArray();
        IReadOnlyList<MatchSample> samples = front.Length >= Minimum && front.Length * 3 >= all.Count ? front : all;
        double Share(Func<MatchSample, bool> has, Func<MatchSample, bool> test) => samples.Count(has) is >= Minimum and var known ? samples.Count(s => has(s) && test(s)) / (double)known : 0;
        double? Mean(Func<MatchSample, double?> value) => samples.Select(value).OfType<double>().ToArray() is { Length: > 0 } known ? known.Average() : null;
        var found = new List<Diagnosis>();
        var speed = Mean(s => s.Performance * s.Megahertz / 100000);
        var draining = Share(s => s is { Plugged: true, Watts: not null }, s => s.Watts <= -2) >= .5;
        var unplugged = Share(s => s.Plugged is not null, s => s.Plugged == false) >= .5;
        // Dos medidas distintas antes de afirmarlo, igual que en Analizar.
        double? braked = samples.Any(s => s.Confirmed is not null) && Share(s => s.Performance is not null && s.Load is not null, s => Slow(s.Performance, s.Load)) >= .5
            ? speed ?? samples.First(s => s.Confirmed is not null).Confirmed : null;
        if (braked is double gigahertz)
        {
            var facts = new BrakeFacts(gigahertz, !unplugged, Draining: draining);
            var cause = BrakeCause.Explain(complete?.Invoke(facts) ?? facts);
            found.Add(cause with { What = BrakeTitle(gigahertz) });
        }
        if (Share(s => s.Graphics != GraphicsUse.Unknown, s => s.Graphics == GraphicsUse.Slow) >= .5 || samples.Count(s => s.Graphics == GraphicsUse.Slow) >= 2 && samples.All(s => s.Graphics != GraphicsUse.Fast))
            found.Add(new("El juego usó la gráfica lenta", Certainty.Sure, "Windows no le dio tu NVIDIA.", "Con el juego abierto, pulsa Analizar y después Optimizar."));
        var heat = Mean(s => s.GpuHeat);
        if (Share(s => s.GpuHeat is not null, s => s.GpuHot) >= .25)
            found.Add(new("La gráfica se frenó", Certainty.Sure, $"Se calentó ({samples.Max(s => s.GpuHeat):N0} °C).", "Levanta la laptop por detrás y destapa las rejillas."));
        if (Share(s => s.GpuHeat is not null, s => s.GpuPower) >= .25)
            found.Add(new("La gráfica se frenó", Certainty.Sure, "No le llegó suficiente energía.", "Conecta el cargador directo a la pared y mira que sus vatios (W) sean los que pide tu laptop."));
        if (unplugged && braked is null)
            found.Add(new("Jugaste sin cargador", Certainty.Sure, "Con batería, la laptop baja su fuerza para durar más.", "Enchúfalo para jugar."));
        else if (draining && braked is null)
            found.Add(new("La batería bajó estando enchufado", Certainty.Likely, "El cargador da menos energía de la que pide el juego.", "Conéctalo directo a la pared y mira sus vatios (W)."));
        if (Share(s => s is { VideoUsed: not null, VideoTotal: > 0 }, s => s.VideoUsed >= s.VideoTotal * .95) >= .3)
            found.Add(new("La memoria de la gráfica se llenó", Certainty.Sure, "Eso da tirones.", "En el juego, baja la calidad de las texturas un nivel."));
        var memory = Mean(s => s.Memory);
        if (Share(s => s.Memory is not null, s => s.Memory >= 90) >= .3)
            found.Add(new("La memoria RAM se llenó", Certainty.Sure, "Había demasiados programas abiertos.", "Elige en «Jugar limpio» cuáles cierro cuando juegas.", NextStep.Games));
        // Cuenta el gasto repartido por toda la partida, no un pico suelto.
        if (samples.Where(s => s.Program is not null).GroupBy(s => s.Program!).Select(g => (Name: g.Key, Use: g.Sum(s => s.ProgramUse) / samples.Count)).OrderByDescending(p => p.Use).FirstOrDefault() is { Name: not null, Use: >= 10 } top)
        {
            var name = GamingApplications.Friendly(top.Name);
            // Con npm start la app vive en el terminal de VS Code: no puede cerrarlo sin cerrarse.
            var host = development && top.Name == "Code";
            found.Add(new("Otro programa le quitó fuerza al juego", Certainty.Sure, $"El {top.Use:N0} % del procesador se fue en {name}.",
                host ? "Con npm start no puedo cerrarlo, porque se cerraría también la app. Con la app instalada, sí." : GamingApplications.FromWindows(top.Name) ? "Es de Windows y suele terminar solo." : GamingApplications.Known(top.Name) ? "Elígelo en «Jugar limpio» y lo cierro cuando juegas." : "No lo conozco. Si no lo necesitas, ciérralo antes de jugar.",
                !host && GamingApplications.Known(top.Name) ? NextStep.Games : NextStep.None));
        }
        if (Share(s => s is { DiskBusy: not null, DiskDelay: not null }, s => s.DiskBusy >= 90 && s.DiskDelay >= 50) >= .2)
            found.Add(new($"El disco {samples.Where(s => s.DiskBusy >= 90 && s.Disk is not null).GroupBy(s => s.Disk).MaxBy(g => g.Count())?.Key?[..1]} no dio abasto", Certainty.Sure, "Tardaba en responder.", "Mientras juegas, no descargues ni copies archivos."));
        // Si nunca respondió, puede que la red no permita medirlo: no se afirma nada.
        var ping = samples.Select(s => s.Ping).OfType<double>().Order().ToArray();
        if (ping.Length > 0 && samples.Count(s => s.Lost == true) >= 2 && Share(s => s.Lost is not null, s => s.Lost == true) >= .05)
            found.Add(new("Tu internet tuvo cortes", Certainty.Sure, "Perdió la conexión varias veces. No es culpa del PC.", "Acércate al router o usa cable de red."));
        else if (ping.Length >= Minimum && ping[ping.Length / 2] >= 150)
            found.Add(new("Tu internet fue lento", Certainty.Sure, $"Tardaba {ping[ping.Length / 2]:N0} ms en responder. No es culpa del PC.", "Acércate al router o pausa las descargas."));
        var gpu = Mean(s => s.GpuUse);
        var graphics = string.Join(", ", new[] { gpu is null ? null : $"{gpu:N0} %", heat is null ? null : $"{heat:N0} °C" }.OfType<string>());
        var numbers = string.Join("  ·  ", new[]
        {
            speed is null ? null : $"Procesador: {speed:N1} GHz",
            graphics.Length == 0 ? null : "Gráfica: " + graphics,
            memory is null ? null : $"Memoria: {memory:N0} %"
        }.OfType<string>());
        return new(game, all[0].At, all[^1].At, found.Take(3).ToArray(), numbers, draining, braked);
    }
    internal static string BrakeTitle(double gigahertz) => $"Te frenó el procesador: fue a {gigahertz:N1} GHz";
    internal static bool Slow(double? performance, double? load) => performance is > 5 and < 50 && load >= 40;
}
