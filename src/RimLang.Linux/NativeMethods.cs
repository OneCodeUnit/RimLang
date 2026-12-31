using System.Runtime.InteropServices;

namespace RimLang.Linux;

internal static class NativeMethods
{
    private const string Gtk = "libgtk-3.so.0";
    private const string Indicator = "RimLangIndicator";

    private const string X11 = "libX11.so.6";

    // AppIndicator maps the primary click to its menu even on an XEmbed-only panel.
    internal static bool HasX11Tray()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) ||
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
            return false;

        nint display = XOpenDisplay(0);
        if (display == 0)
            return false;
        try
        {
            nuint selection = XInternAtom(display, $"_NET_SYSTEM_TRAY_S{XDefaultScreen(display)}", 1);
            return selection != 0 && XGetSelectionOwner(display, selection) != 0;
        }
        finally
        {
            XCloseDisplay(display);
        }
    }

    [DllImport(X11)]
    private static extern nint XOpenDisplay(nint name);

    [DllImport(X11)]
    private static extern int XDefaultScreen(nint display);

    [DllImport(X11)]
    private static extern nuint XInternAtom(nint display, string name, int onlyIfExists);

    [DllImport(X11)]
    private static extern nuint XGetSelectionOwner(nint display, nuint selection);

    [DllImport(X11)]
    private static extern int XCloseDisplay(nint display);

    internal static bool LoadIndicator()
    {
        if (!NativeLibrary.TryLoad("libayatana-appindicator3.so.1", out nint library) &&
            !NativeLibrary.TryLoad("libappindicator3.so.1", out library))
            return false;

        NativeLibrary.SetDllImportResolver(typeof(NativeMethods).Assembly,
            (name, _, _) => name == Indicator ? library : 0);
        return true;
    }

    internal delegate void Signal(nint widget, nint data);
    internal delegate void Popup(nint widget, uint button, uint time, nint data);
    internal delegate int Idle(nint data);

    [DllImport("libgobject-2.0.so.0")]
    internal static extern nuint g_signal_connect_data(nint widget, string signal, nint handler, nint data, nint destroy, int flags);

    [DllImport("libglib-2.0.so.0")]
    internal static extern uint g_idle_add(Idle callback, nint data);

    [DllImport(Indicator)]
    internal static extern nint app_indicator_new(string id, string icon, int category);

    [DllImport(Indicator)]
    internal static extern void app_indicator_set_menu(nint indicator, nint menu);

    [DllImport(Indicator)]
    internal static extern void app_indicator_set_status(nint indicator, int status);

    [DllImport(Gtk)]
    internal static extern int gtk_init_check(nint argc, nint argv);

    [DllImport(Gtk)]
    internal static extern void gtk_main();

    [DllImport(Gtk)]
    internal static extern void gtk_main_quit();

    [DllImport(Gtk)]
    internal static extern nint gtk_status_icon_new_from_file(string path);

    [DllImport(Gtk)]
    internal static extern void gtk_status_icon_set_tooltip_text(nint icon, string text);

    [DllImport(Gtk)]
    internal static extern void gtk_status_icon_set_visible(nint icon, int visible);

    [DllImport(Gtk)]
    internal static extern nint gtk_menu_new();

    [DllImport(Gtk)]
    internal static extern nint gtk_menu_item_new_with_label(string text);

    [DllImport(Gtk)]
    internal static extern void gtk_menu_shell_append(nint menu, nint item);

    [DllImport(Gtk)]
    internal static extern void gtk_widget_show_all(nint widget);

    [DllImport(Gtk)]
    internal static extern void gtk_menu_popup(nint menu, nint parent, nint item, nint position, nint data, uint button, uint time);

    [DllImport(Gtk)]
    internal static extern nint gtk_message_dialog_new(nint parent, int flags, int type, int buttons, string message);

    [DllImport(Gtk)]
    internal static extern void gtk_window_set_title(nint window, string title);

    [DllImport(Gtk)]
    internal static extern nint gtk_dialog_add_button(nint dialog, string title, int response);

    [DllImport(Gtk)]
    internal static extern void gtk_dialog_set_default_response(nint dialog, int response);

    [DllImport(Gtk)]
    internal static extern int gtk_dialog_run(nint dialog);

    [DllImport(Gtk)]
    internal static extern void gtk_dialog_response(nint dialog, int response);

    [DllImport(Gtk)]
    internal static extern void gtk_widget_destroy(nint widget);
}
