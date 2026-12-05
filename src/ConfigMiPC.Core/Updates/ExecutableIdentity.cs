using System.Text.RegularExpressions;
namespace ConfigMiPC.Core;

internal static class ExecutableIdentity
{
    internal static string? CommitFromInformationalVersion(string? info)
    {
        var m = Regex.Match(info ?? "", @"[+.]([a-f0-9]{40})\z");
        return m.Success ? m.Groups[1].Value : null;
    }
}
