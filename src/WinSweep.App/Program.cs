using WinSweep.Core.Utilities;

namespace WinSweep.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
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
            MessageBox.Show("WinSweep could not start.\n\n" + ex.Message, AppPaths.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        try
        {
            AppPaths.EnsureDataDirectories();
            AppPaths.EnsureRules(Path.Combine(AppContext.BaseDirectory, "rules"));
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Startup data preparation failed: " + ex);
            MessageBox.Show("WinSweep could not prepare its data folder.\n\n" + ex.Message, AppPaths.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        Application.ThreadException += (_, e) =>
        {
            AppPaths.WriteLog("UI exception: " + e.Exception);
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
            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Fatal error: " + ex);
            MessageBox.Show("WinSweep stopped because of an unexpected error.\n\n" + ex.Message, AppPaths.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
