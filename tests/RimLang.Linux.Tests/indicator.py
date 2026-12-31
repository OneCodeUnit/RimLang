"""Проверка меню в отдельном сеансе D-Bus без установленной панели."""
import signal
import sys

import dbus
import dbus.service
from dbus.mainloop.glib import DBusGMainLoop
from gi.repository import GLib

DBusGMainLoop(set_as_default=True)
bus = dbus.SessionBus()
loop = GLib.MainLoop()
watcher = "org.kde.StatusNotifierWatcher"


class Watcher(dbus.service.Object):
    @dbus.service.method(watcher, in_signature="s", sender_keyword="sender")
    def RegisterStatusNotifierItem(self, service, sender=None):
        GLib.idle_add(check_menu, sender, service)


def check_menu(sender, path):
    item = bus.get_object(sender, path)
    props = dbus.Interface(item, "org.freedesktop.DBus.Properties")
    menu_path = props.Get("org.kde.StatusNotifierItem", "Menu")
    menu = dbus.Interface(bus.get_object(sender, menu_path), "com.canonical.dbusmenu")
    _, layout = menu.GetLayout(0, -1, ["label"])
    actions = {node[1]["label"]: node[0] for node in layout[2]}
    assert set(actions) == {"Открыть RimLang", "Выход"}

    def exit_after_open():
        menu.Event(actions["Выход"], "clicked", dbus.Int32(0), 0)
        loop.quit()
        return GLib.SOURCE_REMOVE

    GLib.unix_signal_add(GLib.PRIORITY_DEFAULT, signal.SIGUSR1, exit_after_open)
    menu.Event(actions["Открыть RimLang"], "clicked", dbus.Int32(0), 0)


name = dbus.service.BusName(watcher, bus)
panel = Watcher(bus, "/StatusNotifierWatcher")
open(sys.argv[1], "w").close()
loop.run()
