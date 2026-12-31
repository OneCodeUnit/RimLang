using System.Runtime.InteropServices;
using RimLang.Web;
using static RimLang.Linux.NativeMethods;

namespace RimLang.Linux;

internal sealed class TrayMenu(Action openBrowser, LocalApplicationExit exit)
{
    private readonly List<Delegate> _callbacks = [];
    private nint _menu;
    private nint _dialog;
    private Task? _exiting;

    public bool TryRun(CancellationToken stopping)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) &&
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
            return false;

        try
        {
            if (gtk_init_check(0, 0) == 0)
                return false;

            _menu = gtk_menu_new();
            AddItem("Открыть RimLang", openBrowser);
            AddItem("Выход", RequestExit);
            gtk_widget_show_all(_menu);

            string icon = Path.Combine(AppContext.BaseDirectory, "rimlang-icon.svg");
            if (!HasX11Tray() && LoadIndicator())
            {
                nint indicator = app_indicator_new("rimlang", icon, 0);
                app_indicator_set_menu(indicator, _menu);
                app_indicator_set_status(indicator, 1);
            }
            else
            {
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
                    return false;
                nint status = gtk_status_icon_new_from_file(icon);
                gtk_status_icon_set_tooltip_text(status, "RimLang");
                Connect(status, "activate", (Signal)((_, _) => openBrowser()));
                Connect(status, "popup-menu", (Popup)((_, button, time, _) =>
                    gtk_menu_popup(_menu, 0, 0, 0, 0, button, time)));
                gtk_status_icon_set_visible(status, 1);
            }

            Idle quit = _ =>
            {
                if (_dialog != 0)
                {
                    // gtk_dialog_run has its own nested loop. Quit the outer loop on the next iteration.
                    gtk_dialog_response(_dialog, -1);
                    return 1;
                }
                gtk_main_quit();
                return 0;
            };
            _callbacks.Add(quit);
            using var registration = stopping.Register(() => g_idle_add(quit, 0));
            gtk_main();
            _exiting?.GetAwaiter().GetResult();
            GC.KeepAlive(_callbacks);
            return true;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return false;
        }
    }

    private void AddItem(string title, Action action)
    {
        nint item = gtk_menu_item_new_with_label(title);
        Connect(item, "activate", (Signal)((_, _) => action()));
        gtk_menu_shell_append(_menu, item);
    }

    private void Connect(nint widget, string signal, Delegate callback)
    {
        _callbacks.Add(callback);
        g_signal_connect_data(widget, signal, Marshal.GetFunctionPointerForDelegate(callback), 0, 0, 0);
    }

    private void RequestExit()
    {
        if (_exiting is not null || _dialog != 0)
            return;

        if (!exit.IsOperationRunning)
        {
            _exiting = exit.ExitAsync(stopOperation: false);
            return;
        }

        _dialog = gtk_message_dialog_new(0, 1, 2, 0,
            "Операция ещё выполняется. Можно дождаться результата или остановиться в безопасной точке.");
        gtk_window_set_title(_dialog, "Выход из RimLang");
        gtk_dialog_add_button(_dialog, "Отмена", -6);
        gtk_dialog_add_button(_dialog, "Остановить и выйти", 1);
        gtk_dialog_add_button(_dialog, "Дождаться и выйти", 0);
        gtk_dialog_set_default_response(_dialog, -6);
        int choice = gtk_dialog_run(_dialog);
        gtk_widget_destroy(_dialog);
        _dialog = 0;
        if (choice is 0 or 1)
            _exiting = exit.ExitAsync(stopOperation: choice == 1);
    }
}
