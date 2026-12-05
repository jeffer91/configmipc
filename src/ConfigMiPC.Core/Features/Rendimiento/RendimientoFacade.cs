using ConfigMiPC.Core;
using ConfigMiPC.Modules;

namespace ConfigMiPC.Core.Features.Rendimiento;

internal static class RendimientoFacade
{
    internal static Task<string> Hardware(CancellationToken token, IProgress<HardwareService.ProgressInfo>? progress = null) =>
        Task.Run(() => NativeHardware.Read(token, progress), token);

    internal static Task<string> DetailedHardware(CancellationToken token, IProgress<HardwareService.ProgressInfo>? progress = null) =>
        HardwareService.ReadAsync(token, progress);

    internal static Task<PerformanceReading> Capture(CancellationToken token, int seconds = 3,
        IProgress<int>? progress = null, IProgress<MetricSeries[]>? live = null) =>
        Task.Run(() => PerformanceReview.Capture(token, seconds, progress, live), token);

    internal static Task<HealthSnapshot> Health(CancellationToken token,
        IProgress<(int Done, int Total, string Stage)>? progress = null, int seconds = 3) =>
        ComputerHealth.Capture(token, progress, seconds);
}
