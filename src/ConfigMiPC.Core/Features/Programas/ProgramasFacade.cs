using ConfigMiPC.Core;
using ConfigMiPC.Modules;

namespace ConfigMiPC.Core.Features.Programas;

internal static class ProgramasFacade
{
    internal static Task<ProgramLocationSnapshot> CaptureLocations(CancellationToken token) =>
        Task.Run(() => ProgramLocations.Capture(token), token);

    internal static Task<string> Search(string query, bool exact, CancellationToken token) =>
        ProgramService.Query(query, exact, token);

    internal static ProgramEntry[] Catalog() => ProgramService.Catalog.ToArray();
}
