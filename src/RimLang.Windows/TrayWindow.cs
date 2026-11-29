using System.ComponentModel;
using System.Runtime.InteropServices;
using static RimLang.Windows.NativeMethods;

namespace RimLang.Windows;

internal sealed class TrayWindow : IDisposable
{
    private const string WindowClass = "RimLang.NotificationWindow";
    private const uint TrayMessage = 0x8000;
    private const uint OpenMessage = 0x8001;
    private const uint CloseMessage = 0x8002;
    private const uint OpenMenuItem = 1;
    private const uint ExitMenuItem = 2;
    private readonly Action _openBrowser;
    private readonly Action _requestExit;
    private readonly WindowProc _windowProc;
    private readonly nint _module;
    private readonly uint _taskbarCreated;
    private nint _window;
    private bool _registered;
    private bool _iconAdded;

    public TrayWindow(Action openBrowser, Action requestExit)
    {
        _openBrowser = openBrowser;
        _requestExit = requestExit;
        _windowProc = ProcessMessage;
        _module = GetModuleHandle(null);
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");

        try
        {
            var windowClass = new WindowClassData
            {
                Instance = _module,
                ClassName = WindowClass,
                Procedure = _windowProc
            };
            _registered = RegisterClass(ref windowClass) != 0;
            if (!_registered)
                throw new Win32Exception();

            _window = CreateWindowEx(0, WindowClass, "RimLang", 0, 0, 0, 0, 0, 0, 0, _module, 0);
            if (_window == 0)
                throw new Win32Exception();

            if (!AddIcon())
                throw new InvalidOperationException("Не удалось добавить значок RimLang.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void RequestOpen()
    {
        nint window = _window;
        if (window != 0)
            PostMessage(window, OpenMessage, 0, 0);
    }

    public void Close()
    {
        nint window = _window;
        if (window != 0)
            PostMessage(window, CloseMessage, 0, 0);
    }

    public void Run()
    {
        int result;
        while ((result = GetMessage(out Message message, 0, 0, 0)) > 0)
        {
            TranslateMessage(ref message);
            DispatchMessage(ref message);
        }
        if (result < 0)
            throw new Win32Exception();
    }

    private nint ProcessMessage(nint window, uint message, nint wParam, nint lParam)
    {
        if (_taskbarCreated != 0 && message == _taskbarCreated && _window != 0)
        {
            _iconAdded = false;
            AddIcon();
            return 0;
        }

        switch (message)
        {
            case OpenMessage:
                _openBrowser();
                return 0;
            case TrayMessage:
                switch ((ushort)lParam)
                {
                    case 0x0400: // NIN_SELECT
                    case 0x0401: // NIN_KEYSELECT
                        _openBrowser();
                        break;
                    case 0x007B: // WM_CONTEXTMENU
                        ShowMenu();
                        break;
                }
                return 0;
            case 0x0010: // WM_CLOSE
                _requestExit();
                return 0;
            case CloseMessage:
                RemoveIcon();
                DestroyWindow(window);
                return 0;
            case 0x0002: // WM_DESTROY
                _window = 0;
                PostQuitMessage(0);
                return 0;
            default:
                return DefWindowProc(window, message, wParam, lParam);
        }
    }

    private void ShowMenu()
    {
        nint menu = CreatePopupMenu();
        if (menu == 0)
            return;

        try
        {
            if (!AppendMenu(menu, 0, OpenMenuItem, "Открыть RimLang") ||
                !AppendMenu(menu, 0, ExitMenuItem, "Выход") ||
                !GetCursorPos(out Point position))
            {
                return;
            }

            SetForegroundWindow(_window);
            uint command = TrackPopupMenuEx(menu, 0x0182, position.X, position.Y, _window, 0);
            PostMessage(_window, 0, 0, 0); // Required for repeated popup menus from the notification area.
            if (command == OpenMenuItem)
                _openBrowser();
            if (command == ExitMenuItem)
                PostMessage(_window, 0x0010, 0, 0);
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private bool AddIcon()
    {
        var icon = NotificationIcon.Create(_window);
        icon.Flags = 0x87; // NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP
        icon.Callback = TrayMessage;
        icon.Icon = LoadIcon(0, 32512); // IDI_APPLICATION
        icon.Tooltip = "RimLang";
        _iconAdded = ShellNotifyIcon(0, ref icon); // NIM_ADD
        if (!_iconAdded)
            return false;

        icon.Version = 4; // NOTIFYICON_VERSION_4
        return ShellNotifyIcon(4, ref icon); // NIM_SETVERSION
    }

    private void RemoveIcon()
    {
        if (!_iconAdded)
            return;

        var icon = NotificationIcon.Create(_window);
        ShellNotifyIcon(2, ref icon); // NIM_DELETE
        _iconAdded = false;
    }

    public void Dispose()
    {
        RemoveIcon();
        if (_window != 0)
        {
            DestroyWindow(_window);
            _window = 0;
        }
        if (_registered)
        {
            UnregisterClass(WindowClass, _module);
            _registered = false;
        }
        GC.KeepAlive(_windowProc);
    }
}
