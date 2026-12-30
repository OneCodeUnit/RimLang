const reconnectDialog = document.getElementById('components-reconnect-modal');
reconnectDialog.addEventListener('cancel', event => event.preventDefault());

reconnectDialog.addEventListener('components-reconnect-state-changed', event => {
    if (event.detail.state === 'show' && !reconnectDialog.open)
        reconnectDialog.showModal();
    else if (event.detail.state === 'hide' && reconnectDialog.open)
        reconnectDialog.close();
    else if (event.detail.state === 'failed')
        document.addEventListener('visibilitychange', retryWhenVisible);
    else if (event.detail.state === 'rejected')
        location.reload();
});

document.getElementById('reconnect-retry').addEventListener('click', retry);
document.getElementById('reconnect-resume').addEventListener('click', resume);

async function retry() {
    document.removeEventListener('visibilitychange', retryWhenVisible);
    try {
        if (!await Blazor.reconnect()) {
            if (await Blazor.resumeCircuit())
                reconnectDialog.close();
            else
                location.reload();
        }
    } catch {
        document.addEventListener('visibilitychange', retryWhenVisible);
    }
}

async function retryWhenVisible() {
    if (document.visibilityState === 'visible')
        await retry();
}

async function resume() {
    try {
        if (!await Blazor.resumeCircuit())
            location.reload();
    } catch {
        reconnectDialog.classList.replace('components-reconnect-paused', 'components-reconnect-resume-failed');
    }
}
