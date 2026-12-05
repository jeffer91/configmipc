using ConfigMiPC.Core;
using ConfigMiPC.Modules;

namespace ConfigMiPC.Core.Features.Ajustes;

internal static class AjustesFacade
{
    internal static HistoryItem[] History() => LocalHistory.Read();

    internal static GuardianSettings GuardianSettings() => GuardianStore.Settings();

    internal static RuleSettings Rules() => RuleStore.Load();

    internal static Task<ReleaseCheck?> CheckUpdates(CancellationToken token) => UpdateService.Check(token);
}
