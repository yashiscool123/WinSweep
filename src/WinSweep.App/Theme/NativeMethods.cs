using System.Runtime.InteropServices;

namespace WinSweep.App.Theme;

internal static class NativeMethods
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? subApplicationName, string? subIdList);

    public static void UseDarkTitleBar(Form form)
    {
        try
        {
            if (!form.IsHandleCreated) return;
            int enabled = 1;
            if (DwmSetWindowAttribute(form.Handle, 20, ref enabled, sizeof(int)) != 0)
                DwmSetWindowAttribute(form.Handle, 19, ref enabled, sizeof(int));
        }
        catch
        {
            // Older Windows builds do not support the dark title bar attribute.
        }
    }

    public static void UseDarkScrollbars(Control control)
    {
        try
        {
            if (control.IsHandleCreated)
                SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
        }
        catch
        {
        }
    }
}
