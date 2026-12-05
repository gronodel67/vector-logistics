for (const button of document.querySelectorAll('[data-copy]')) {
    if (!navigator.clipboard) continue;
    button.hidden = false;
    button.addEventListener('click', async () => {
        const status = button.nextElementSibling;
        try {
            await navigator.clipboard.writeText(document.getElementById(button.dataset.copy).textContent);
            status.textContent = button.dataset.done;
        } catch {
            status.textContent = button.dataset.failed;
        }
    });
}
