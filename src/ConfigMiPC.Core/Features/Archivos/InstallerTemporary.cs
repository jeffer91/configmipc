using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;
// Scope to an authorized WinGet child only; never edit Windows or user-wide environment.
internal static class InstallerTemporary
{
    internal static bool Available()
    {
        try
        {
            _ = PreferredPaths.Target();
            return true;
        }
        catch { return false; }
    }
    internal static string? Apply(ProcessStartInfo psi, bool requested, string source)
    {
        if (!requested || source != "winget")
            return null;
        var target = PreferredPaths.Target();
        var volume = MigrationNative.VolumeId(target.Root);
        if (string.Equals(target.Root, Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase))
            throw new IOException("La unidad secundaria no puede ser la unidad de Windows.");
        var user = WindowsIdentity.GetCurrent().User ?? throw new IOException("No se pudo identificar al usuario.");
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var trusted = new[] { user, system, admins };
        var root = new DirectoryInfo(target.Root);
        PreferredPaths.CheckDirectory(root.FullName);
        // Reject a root with broad direct rights to delete children or alter permissions.
        var dangerous = FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
        foreach (FileSystemAccessRule rule in root.GetAccessControl(AccessControlSections.Access).GetAccessRules(true, true, typeof(SecurityIdentifier)))
            if (rule.AccessControlType == AccessControlType.Allow && (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0 &&
                (rule.FileSystemRights & dangerous) != 0 && !trusted.Contains((SecurityIdentifier)rule.IdentityReference))
                throw new IOException("La unidad secundaria tiene permisos amplios sobre sus carpetas; revisa sus permisos antes de redirigir instaladores.");
        // A new directory with its ACL set at creation, no reuse of existing paths.
        var destination = Path.Combine(target.Root, "ConfigMiPC-Temp-" + Guid.NewGuid().ToString("N"));
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        security.SetOwner(user);
        foreach (var sid in trusted.Distinct())
            security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        if (MigrationNative.VolumeId(target.Root) != volume || PreferredPaths.Target().Root != target.Root)
            throw new IOException("Cambió la unidad secundaria.");
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new IOException("La carpeta temporal ya existe.");
        var directory = new DirectoryInfo(destination);
        directory.Create(security);
        PreferredPaths.CheckDirectory(destination);
        var actual = directory.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        if (!actual.AreAccessRulesProtected || !user.Equals(actual.GetOwner(typeof(SecurityIdentifier))) ||
            actual.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Any(r =>
                r.IsInherited || r.AccessControlType != AccessControlType.Allow || !trusted.Contains((SecurityIdentifier)r.IdentityReference)))
            throw new IOException("No se verificaron los permisos privados de los temporales.");
        if (MigrationNative.VolumeId(target.Root) != volume || PreferredPaths.Target().Root != target.Root)
            throw new IOException("Cambió la unidad secundaria antes de iniciar WinGet.");
        SetChildEnvironment(psi, destination);
        return destination;
    }
    internal static void SetChildEnvironment(ProcessStartInfo psi, string destination)
    {
        if (psi.UseShellExecute || !Path.IsPathFullyQualified(destination))
            throw new IOException("No se puede configurar el entorno del instalador.");
        psi.Environment["TEMP"] = destination;
        psi.Environment["TMP"] = destination;
    }
}
