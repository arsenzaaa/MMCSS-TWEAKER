using System.Runtime.InteropServices;

namespace MmcssTweaker.Windows;

public static class NativeMethods
{
    public const uint ATTACH_PARENT_PROCESS = 0xFFFFFFFF;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern int SetCurrentProcessExplicitAppUserModelID(string appID);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AttachConsole(uint dwProcessId);
}
