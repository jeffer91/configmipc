using ConfigMiPC.Core;
using ConfigMiPC.Modules;

namespace ConfigMiPC.Core.Features.Archivos;

internal static class ArchivosFacade
{
    internal static Task<AuditResult> Audit(CancellationToken token, IProgress<string>? progress = null,
        int maxSeconds = 90, Func<bool>? shouldYield = null) =>
        Task.Run(() => AuditService.Scan(token, progress, maxSeconds, shouldYield), token);

    internal static Task<DuplicateScan> Duplicates(CancellationToken token, IProgress<string>? progress = null) =>
        Task.Run(() => DuplicateService.Scan(token, progress), token);

    internal static MigrationPlan PreviewMigration(string path) => MigrationService.Preview(path);
}
