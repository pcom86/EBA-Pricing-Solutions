export function flushActiveEdit() {
    const active = document.activeElement;
    if (active instanceof HTMLElement
        && active.closest("main")
        && active.matches("input, textarea, select")) {
        if (active instanceof HTMLInputElement && active.validity.badInput) {
            active.reportValidity();
            return false;
        }
        active.blur();
    }
    return true;
}
