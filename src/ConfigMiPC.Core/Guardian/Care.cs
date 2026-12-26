using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal enum CareLevel { Good, Notice, Urgent }
internal sealed record CareNotice(string Key, string Text, string Page, bool Urgent);
// Lo que se guarda para no repetir avisos.
internal sealed record CareMemory(Dictionary<string, DateTimeOffset> Told, Dictionary<string, int> DiskErrors, string[]? Startup = null, DateTimeOffset? Week = null)
{
    internal static CareMemory Empty => new([], []);
}
internal sealed record CareFacts(double? BrakedAt, Dictionary<string, int> DiskErrors, StartupProgram[] Startup, string[] Problems, long FreeBytes, long LostBytes, bool Tight);

// Decide qué avisar y con qué palabras. No mide ni cambia nada.
internal static class Care
{
    internal const string Key = "care-memory";
    internal static readonly TimeSpan Repeat = TimeSpan.FromDays(7);
    internal static (CareLevel Level, string Text) Status(CareFacts facts) => facts.BrakedAt is not null ? (CareLevel.Urgent, "Tu procesador está frenado")
        : facts.DiskErrors.FirstOrDefault(d => d.Value > 0) is { Key: not null } bad ? (facts.Tight ? CareLevel.Urgent : CareLevel.Notice, $"El disco {bad.Key} dio errores este mes")
        : facts.Tight ? (CareLevel.Urgent, "El disco C se está llenando")
        : facts.Problems.Length > 0 ? (CareLevel.Notice, facts.Problems.Length == 1 ? "Hay 1 cosa por mejorar" : $"Hay {facts.Problems.Length} cosas por mejorar")
        : (CareLevel.Good, "Todo está bien");
    internal static (CareNotice[] Notices, CareMemory Memory) Decide(CareFacts facts, CareMemory memory, DateTimeOffset now)
    {
        var notices = new List<CareNotice>();
        if (facts.BrakedAt is double speed)
            notices.Add(new("procesador", $"Tu procesador está frenado ({speed:N1} GHz). Pulsa para ver por qué.", "inicio", true));
        foreach (var (disk, count) in facts.DiskErrors)
            if (count > memory.DiskErrors.GetValueOrDefault(disk))
                notices.Add(new("disco-" + disk + "-" + count, $"El disco {disk} tuvo errores nuevos. Guarda copia de lo importante.", "inicio", true));
        if (facts.LostBytes >= 5L * 1073741824)
            notices.Add(new("crecimiento", $"El disco C perdió {OneClick.SizeText(facts.LostBytes)} esta semana. ¿Lo revisamos?", "espacio", false));
        // La primera vez solo se aprende qué hay; después se avisa de lo nuevo.
        if (memory.Startup is { } known)
            foreach (var program in facts.Startup.Where(p => p.Advice != StartupAdvice.Keep && !known.Contains(p.Id, StringComparer.OrdinalIgnoreCase)).Take(1))
                notices.Add(new("inicio-" + program.Id, $"{program.Name} ahora se abre al encender. ¿Lo quito?", "programas", false));
        if (facts.Problems.Length > 0)
            notices.Add(new("mejoras-" + string.Join("|", facts.Problems), facts.Problems[0] + "." + (facts.Problems.Length == 1 ? "" : facts.Problems.Length == 2 ? " Y hay otra cosa por mejorar." : $" Y hay {facts.Problems.Length - 1} cosas más.") + " Pulsa para arreglarlo.", "inicio", false));
        var fresh = notices.Where(n => !memory.Told.TryGetValue(n.Key, out var last) || now - last >= Repeat).ToArray();
        // Un aviso urgente y uno normal como máximo: lo parecido no se amontona.
        var chosen = new[] { fresh.FirstOrDefault(n => n.Urgent), fresh.FirstOrDefault(n => !n.Urgent) }.OfType<CareNotice>().ToList();
        var week = memory.Week ?? now;
        if (now - week >= Repeat)
        {
            week = now;
            if (chosen.All(n => n.Urgent))
                chosen.Add(new("semana", "Resumen de la semana: " + (Status(facts) is { Level: CareLevel.Good } ? "todo bien." : Status(facts).Text.ToLowerInvariant() + ".") +
                    $" C tiene {OneClick.SizeText(facts.FreeBytes)} libres.", "inicio", false));
        }
        var told = memory.Told.Where(t => now - t.Value < TimeSpan.FromDays(60)).ToDictionary(t => t.Key, t => t.Value);
        foreach (var notice in chosen)
            told[notice.Key] = now;
        // Lo que quedó sin decir se recuerda como nuevo para la próxima vez.
        var disks = facts.DiskErrors.ToDictionary(d => d.Key, d => d.Value > memory.DiskErrors.GetValueOrDefault(d.Key) && !told.ContainsKey($"disco-{d.Key}-{d.Value}") ? memory.DiskErrors.GetValueOrDefault(d.Key) : d.Value);
        var startup = facts.Startup.Where(p => memory.Startup is null || p.Advice == StartupAdvice.Keep || memory.Startup.Contains(p.Id, StringComparer.OrdinalIgnoreCase) || told.ContainsKey("inicio-" + p.Id));
        return (chosen.ToArray(), new(told, disks, startup.Select(p => p.Id).ToArray(), week));
    }
    internal static CareFacts Read(OneClickReview review, GuardianDisk[] history, CancellationToken token)
    {
        var volumes = VolumeService.Read();
        var system = volumes.FirstOrDefault(v => v.IsSystem);
        var past = system is null ? null : history.Where(d => d.Root == system.Root && d.Serial == system.Serial).MinBy(d => d.Date);
        return new(review.BrakedAt, volumes.Where(v => v.Format == "NTFS").ToDictionary(v => v.Root[..1], v => DiskHealth.Errors(v.Root, token)), StartupPrograms.Read(),
            review.Problems.Where(p => p.Suggested).Select(p => p.Title).ToArray(), system?.FreeBytes ?? 0, system is null || past is null ? 0 : Math.Max(0, past.FreeBytes - system.FreeBytes),
            system is not null && OneClick.Tight(system.FreeBytes, system.TotalBytes));
    }
}
