using WinSweep.App;
using WinSweep.Core.Utilities;

namespace WinSweep.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Service modes run without UI: the service host (SCM), or the elevated install/remove helpers.
        if (args.Length > 0)
        {
            if (args[0].Equals("--service", StringComparison.OrdinalIgnoreCase))
                return ServiceMode.RunService();
            if (args[0].Equals("--service-install", StringComparison.OrdinalIgnoreCase))
                return ServiceMode.InstallHelper(args.Length > 1 ? args[1] : "");
            if (args[0].Equals("--service-remove", StringComparison.OrdinalIgnoreCase))
                return ServiceMode.RemoveHelper();
        }

        bool startInBackground = args.Any(a => a.Equals("--background", StringComparison.OrdinalIgnoreCase));

        // SetCompatibleTextRenderingDefault must run before anything can create a window handle.
        // SetColorMode can pump messages on some systems, so it comes after this call.
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
#pragma warning disable WFO5001
            try { Application.SetColorMode(SystemColorMode.Dark); } catch { }
#pragma warning restore WFO5001
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Startup UI setup failed: " + ex);
            if (!startInBackground)
                MessageBox.Show("WinSweep could not start.\n\n" + ex.Message, AppPaths.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }

        try
        {
            AppPaths.EnsureDataDirectories();
            AppPaths.EnsureRules(Path.Combine(AppContext.BaseDirectory, "rules"));
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Startup data preparation failed: " + ex);
            if (!startInBackground)
                MessageBox.Show("WinSweep could not prepare its data folder.\n\n" + ex.Message, AppPaths.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }

        Application.ThreadException += (_, e) =>
        {
            AppPaths.WriteLog("UI exception: " + e.Exception);
            if (!startInBackground)
                MessageBox.Show("An unexpected error occurred.\n\n" + e.Exception.Message, AppPaths.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            AppPaths.WriteLog("Unhandled exception: " + e.ExceptionObject);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppPaths.WriteLog("Unobserved task exception: " + e.Exception);
            e.SetObserved();
        };

        try
        {
            Application.Run(new MainForm(startInBackground));
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Fatal error: " + ex);
            if (!startInBackground)
                MessageBox.Show("WinSweep stopped because of an unexpected error.\n\n" + ex.Message, AppPaths.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        return 0;
    }
}
