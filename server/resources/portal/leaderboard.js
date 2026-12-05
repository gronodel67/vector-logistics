function focusRow() {
    const id = window.location.hash.slice(1);
    if (id.startsWith('player-') || id === 'my-row') {
        const row = document.getElementById(id)?.closest('a');
        (row ?? document.getElementById('ranking'))?.focus();
    }
}

window.addEventListener('hashchange', focusRow);
for (const image of document.querySelectorAll('.leaderboard-avatar img')) {
    if (image.complete && !image.naturalWidth) image.hidden = true;
    image.addEventListener('error', () => { image.hidden = true; }, {once: true});
}
for (const row of document.querySelectorAll('a.leaderboard-player')) {
    row.addEventListener('click', event => {
        if (event.button || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        history.replaceState(null, '', '#' + row.id);
    });
}
window.addEventListener('pageshow', event => {
    if (event.persisted) window.location.reload();
    else requestAnimationFrame(focusRow);
});
