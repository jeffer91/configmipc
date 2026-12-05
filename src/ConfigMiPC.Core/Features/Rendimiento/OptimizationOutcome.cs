using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record OutcomeRow(Guid Id, DateTimeOffset Date, string Action, string Metric, DateTimeOffset Before, DateTimeOffset After, double Change, string Verdict);
internal static class OptimizationOutcome
{
    private const string Key = "optimization-outcomes";
    internal static readonly string[] Actions = ["Cerrar aplicaciones secundarias", "Ajustar energía", "Deshabilitar inicio automático", "Aplazar trabajo intensivo", "Otra optimización"];
    internal static readonly string[] Metrics = ["CPU", "RAM", "Disco"];
    internal static OutcomeRow[] History(LocalDatabase? db = null) => (db ?? LocalDatabase.Default).Read<OutcomeRow[]>(Key) ?? [];
    internal static OutcomeRow Evaluate(string action, string metric, PerformanceReading before, PerformanceReading after, bool comparable)
    {
        if (!comparable || !Actions.Contains(action) || !Metrics.Contains(metric) || before.Date >= after.Date || after.Date - before.Date > TimeSpan.FromMinutes(30))
            throw new ArgumentException("Selecciona dos capturas consecutivas en condiciones comparables, separadas por no más de 30 minutos.");
        double? Read(PerformanceReading r) => metric switch
        {
            "CPU" => r.Cpu,
            "RAM" => r.Memory,
            _ => r.Disk
        };
        var x = Read(before);
        var y = Read(after);
        if (x is not double a || y is not double b || !double.IsFinite(a) || !double.IsFinite(b) || a < 0 || a > 100 || b < 0 || b > 100)
            throw new ArgumentException("Mediciones incompletas o inválidas.");
        double change = b - a;
        return new(Guid.NewGuid(), DateTimeOffset.Now, action, metric, before.Date, after.Date, change, change <= -5 ? "Carga menor observada" : change >= 5 ? "Carga mayor observada" : "Sin variación relevante");
    }
    internal static bool Valid(OutcomeRow row, DateTimeOffset now) => row.Id != Guid.Empty && Actions.Contains(row.Action) && Metrics.Contains(row.Metric) && row.Before < row.After && row.After - row.Before <= TimeSpan.FromMinutes(30) && row.After <= row.Date && row.Date <= now && double.IsFinite(row.Change) && Math.Abs(row.Change) <= 100 && row.Verdict == (row.Change <= -5 ? "Carga menor observada" : row.Change >= 5 ? "Carga mayor observada" : "Sin variación relevante");
    internal static void Save(OutcomeRow row, LocalDatabase? db = null)
    {
        db ??= LocalDatabase.Default;
        var old = History(db);
        if (old.Any(x => x.Before == row.Before && x.After == row.After && x.Metric == row.Metric))
            throw new InvalidOperationException("Este par y recurso ya fueron valorados; no se duplican resultados.");
        db.Write(Key, old.Prepend(row).Take(200).ToArray());
    }
    internal static string Advice(string action, string metric, OutcomeRow[] history)
    {
        var rows = history.Where(x => x.Action == action && x.Metric == metric).Take(10).ToArray();
        if (rows.Length < 3)
            return "Evidencia insuficiente: se necesitan tres comparaciones independientes.";
        var reduced = rows.Count(x => x.Verdict == "Carga menor observada");
        var increased = rows.Count(x => x.Verdict == "Carga mayor observada");
        return $"{reduced}/{rows.Length} comparaciones con carga menor; {increased} con carga mayor. " + (increased * 2 >= rows.Length ? "Revisar antes de repetir." : reduced * 2 > rows.Length ? "Candidato para revisión preferente, si la carga es equivalente." : "Sin tendencia clara.") + " No demuestra causalidad ni mejora de FPS.";
    }
}
