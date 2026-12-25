using ConfigMiPC.Core;
using ConfigMiPC.Modules;

internal static class HomeSummaryTests
{
    internal static void Run(Action<bool, string> assert)
    {
        static VolumeInfo Disk(double free, double total) =>
            new("C:\\", "", "NTFS", "1", (long)(total * 1073741824), (long)(free * 1073741824), true);
        assert(HomeSummary.Build(Disk(40, 118), 20, 42, null).Title.StartsWith("Revisando"), "Inicio: mientras revisa no afirma nada");
        assert(HomeSummary.Build(Disk(40, 118), 20, 42, 0) is { Title: "Tu PC está bien", FreeSpace: true, Tone: HomeTone.Good }, "Inicio: poco espacio sugiere liberar sin alarmar");
        assert(HomeSummary.Build(Disk(80, 118), 20, 42, 0) is { Title: "Todo está bien", FreeSpace: false }, "Inicio: todo bien");
        assert(HomeSummary.Build(Disk(8, 118), 20, 95, 3) is { FreeSpace: true, Tone: HomeTone.Urgent }, "Inicio: disco casi lleno va primero");
        assert(HomeSummary.Build(Disk(80, 118), 20, 42, 2).Detail.Contains("2 cosas") && HomeSummary.Build(Disk(80, 118), 20, 42, 1).Detail.Contains("una cosa"), "Inicio: dice cuántas cosas puede mejorar");
        assert(HomeSummary.Build(Disk(8, 118), 100, 95, 3, "FC 26").Title == "Estás jugando", "Inicio: el juego tiene prioridad");
        assert(HomeSummary.Build(null, null, null, 0).Tone == HomeTone.Notice, "Inicio: sin datos no afirma que todo esté bien");
        assert(HomeSummary.Processor(null) == "Sin datos" && HomeSummary.Processor(100) == "Muy ocupado" && HomeSummary.Processor(20) == "Tranquilo" &&
            HomeSummary.Memory(42) == "Bien" && HomeSummary.Space(Disk(857, 954)) == "Muy libre" && HomeSummary.Letter(Disk(1, 2)) == "C",
            "Inicio: indicadores en palabras sencillas");
    }
}
