using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using MmcssTweaker.Core;
using MmcssTweaker.Windows;

namespace MmcssTweaker.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var preferences = Preferences.Load();
        var l = new Strings(preferences.Russian);
        var args = e.Args.Select(arg => arg.ToLowerInvariant()).ToArray();
        MmcssPreset? requested = args switch
        {
            ["--auto-optimize", "performance"] => MmcssPreset.Performance,
            ["--auto-optimize", "internet"] => MmcssPreset.Internet,
            _ => null
        };
        string option = args.Length switch { 0 => "--gui", 1 => args[0], _ => requested.HasValue ? "--auto-optimize" : "" };
        bool cli = option != "--gui";
        if (cli)
        {
            NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
            Console.OutputEncoding = Encoding.UTF8;
            if (option is "--help" or "-h" or "/?")
            {
                Console.WriteLine($"MMCSS Tweaker\n{l["Cli_OptionGui"]}\n{l["Cli_OptionAutoOptimize"]}");
                Shutdown(0);
                return;
            }
            if (option != "--auto-optimize")
            {
                Console.WriteLine(l["Cli_InvalidArgs"]);
                Shutdown(2);
                return;
            }
        }

        void Fail(string message)
        {
            if (cli) Console.WriteLine(message);
            else MessageBox.Show(message, "MMCSS Tweaker", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            Fail(args.Exception.Message);
        };
        try
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ||
                RuntimeInformation.ProcessArchitecture is not (Architecture.X64 or Architecture.Arm64))
            {
                Fail(l["Unsupported"]);
                return;
            }
            if (!AdminUtils.IsRunningAsAdmin())
            {
                if (AdminUtils.RelaunchAsAdmin(e.Args, cli) is int exitCode) Shutdown(exitCode);
                else Fail(l["Msg_AdminRequired"]);
                return;
            }

            var service = new SettingsService(Path.Combine(Preferences.Folder, "Backups"));
            if (cli)
            {
                bool interactive = requested == null;
                var snapshot = service.Read();
                if (requested == null)
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    var dialog = new ProfileDialog(null, l, snapshot.HasNetAdapterCx, rssCpu: snapshot.RxEditable ? snapshot.Target?.Cpu : null,
                        assignAffinity: snapshot.Target?.AssignAffinity == true);
                    if (dialog.ShowDialog() != true || dialog.Selection == null)
                    {
                        Shutdown(3);
                        return;
                    }
                    requested = dialog.Selection;
                }
                else if (snapshot.HasNetAdapterCx)
                    requested = requested == MmcssPreset.Performance ? MmcssPreset.NetAdapterCx : MmcssPreset.NetAdapterCxInternet;
                service.Optimize(requested.Value, snapshot.Target);
                if (interactive) new NoticeDialog(null, l, Notice.Applied).ShowDialog();
                Console.WriteLine(l["Cli_AutoOptimizeSuccess"]);
                Shutdown(0);
                return;
            }

            NativeMethods.SetCurrentProcessExplicitAppUserModelID("com.beyondperformance.mmcsstweaker.1");
            MainWindow = new MainWindow(service, preferences);
            MainWindow.Show();
        }
        catch (Exception ex) { Fail(ex.Message); }
    }
}
