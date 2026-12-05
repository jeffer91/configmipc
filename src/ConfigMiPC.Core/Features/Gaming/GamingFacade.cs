using ConfigMiPC.Core;
using ConfigMiPC.Modules;

namespace ConfigMiPC.Core.Features.Gaming;

internal static class GamingFacade
{
    internal static GameIdentity[] Detect() => GamingSession.Detect();

    internal static Task<string> Capture(CancellationToken token, bool lightweight = false) =>
        GamingReview.Capture(token, lightweight);

    internal static GamingReading[] History() => GamingReview.History();
}
