"use strict";

async function openSession() {
    const ticket = location.hash.slice(1);
    if (!ticket) return;

    const status = document.getElementById("launch-status");
    history.replaceState(null, "", location.pathname);
    if (!/^[0-9A-F]{64}$/.test(ticket)) return;

    const form = document.getElementById("launch-form");
    const data = new FormData(form);
    data.set("ticket", ticket);
    status.textContent = "Вход в RimLang…";
    try {
        const response = await fetch(form.action, { method: "POST", body: data });
        if (response.ok) {
            location.replace("/");
            return;
        }
    } catch {
        // The local process may have stopped while the tab was opening.
    }
    status.textContent = "Вход не выполнен. Откройте RimLang заново.";
}

void openSession();
