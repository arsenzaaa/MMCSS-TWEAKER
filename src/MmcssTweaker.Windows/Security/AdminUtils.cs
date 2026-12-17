using System.Diagnostics;
using System.Security.Principal;

namespace MmcssTweaker.Windows;

public static class AdminUtils
{
    public static bool IsRunningAsAdmin()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static int? RelaunchAsAdmin(string[] args, bool wait)
    {
        try
        {
            string exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
            if (string.IsNullOrWhiteSpace(exePath))
                return null;

            var psi = new ProcessStartInfo(exePath)
            {
                UseShellExecute = true,
                Verb = "runas"
            };

            foreach (string arg in args) psi.ArgumentList.Add(arg);
            using var child = Process.Start(psi);
            if (child is null) return null;
            if (!wait) return 0;
            child.WaitForExit();
            return child.ExitCode;
        }
        catch
        {
            return null;
        }
    }
}
