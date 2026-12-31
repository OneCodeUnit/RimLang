#!/usr/bin/env bash
set -euo pipefail

app=src/RimLang.Linux/bin/Release/net11.0/RimLang.Linux
work=$(mktemp -d)
export RIMLANG_SETTINGS_DIRECTORY="$work/settings"
export PATH="$work:$PATH"
mkdir "$RIMLANG_SETTINGS_DIRECTORY"

# Подменяем системный браузер. Не сохраняем код входа.
cat > "$work/xdg-open" <<'BROWSER'
#!/usr/bin/env bash
set -eu
[[ $# == 1 && "$1" == /*/RimLang-login-*/login.html ]]
[[ $(stat -c %a "$1") == 600 && $(stat -c %a "$(dirname "$1")") == 700 ]]
grep -Eo 'http://rimlang-[a-f0-9]+\.localhost:[0-9]+/launch' "$1" >> "$RIMLANG_SETTINGS_DIRECTORY/opened"
BROWSER
chmod +x "$work/xdg-open"

cleanup() {
    if [[ -n ${pid:-} ]]; then kill "$pid" 2>/dev/null || true; fi
    if [[ -n ${panel:-} ]]; then kill "$panel" 2>/dev/null || true; fi
    if [[ -n ${compositor:-} ]]; then kill "$compositor" 2>/dev/null || true; fi
    rm -rf "$work"
}
trap cleanup EXIT

wait_for_tabs() {
    for attempt in {1..100}; do
        if [[ -f "$work/settings/opened" && $(wc -l < "$work/settings/opened") -eq $1 ]]; then
            return
        fi
        sleep 0.1
    done
    echo "Не открылась вкладка $1" >&2
    exit 1
}

if [[ ${1:-} == x11 ]]; then
    unset WAYLAND_DISPLAY
    stalonetray --geometry 1x1+0+0 --icon-size 24 --slot-size 32 &
    panel=$!
elif [[ ${1:-} == wayland ]]; then
    unset DISPLAY
    export XDG_RUNTIME_DIR="$work" WAYLAND_DISPLAY=wayland-test
    weston --backend=headless-backend.so --socket="$WAYLAND_DISPLAY" --log="$work/weston.log" &
    compositor=$!
    for attempt in {1..100}; do
        [[ -S "$work/$WAYLAND_DISPLAY" ]] && break
        sleep 0.1
    done
    python3 "$(dirname "$0")/indicator.py" "$work/ready" &
    panel=$!
    for attempt in {1..100}; do
        [[ -f "$work/ready" ]] && break
        sleep 0.1
    done
else
    unset DISPLAY WAYLAND_DISPLAY
fi

"$app" &
pid=$!
if [[ ${1:-} != wayland ]]; then
    wait_for_tabs 1
    "$app"
fi
wait_for_tabs 2
if [[ ${1:-} == x11 ]]; then
    xdotool sleep 1 mousemove 16 16 click 1
    wait_for_tabs 3
    xdotool click 3 sleep 0.3 key Down Return
    wait_for_tabs 4
    xdotool mousemove 16 16 click 3 sleep 0.3 key End Return
elif [[ ${1:-} == wayland ]]; then
    # При выходе хост удаляет страницы входа. Обе уже прочитаны подменным браузером.
    kill -USR1 "$panel"
elif [[ -z ${panel:-} ]]; then
    kill -TERM "$pid"
fi
[[ $(sort -u "$work/settings/opened" | wc -l) -eq 1 ]]
for attempt in {1..100}; do
    if ! kill -0 "$pid" 2>/dev/null; then
        wait "$pid"
        pid=
        exit 0
    fi
    sleep 0.1
done
echo "Сервер не завершился" >&2
exit 1
