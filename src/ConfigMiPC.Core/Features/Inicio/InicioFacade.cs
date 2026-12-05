using ConfigMiPC.Core;
using ConfigMiPC.Modules;

namespace ConfigMiPC.Core.Features.Inicio;

internal static class InicioFacade
{
    internal static SetupEntry[] Preview() => SetupService.Preview();

    internal static Task<SetupEntry[]> Prepare(string root, string volume, bool shortcuts, CancellationToken token) =>
        Task.Run(() => SetupService.Create(root, volume, shortcuts, token), token);

    internal static IReadOnlyList<VolumeInfo> Volumes() => VolumeService.Read();
}
