const handlers = new WeakMap();

export function attach(grid, receiver) {
    const state = { selected: [], page: grid.closest(".tt-page") };
    state.paste = event => {
        const cell = event.target.closest("[data-row][data-column]");
        if (!cell || !grid.contains(cell) || cell.disabled) return;
        const text = event.clipboardData?.getData("text/plain");
        if (!text) return;
        event.preventDefault();
        const error = grid.querySelector("[data-paste-error]");
        error.hidden = true;
        receiver.invokeMethodAsync("PasteAsync", Number(cell.dataset.row), Number(cell.dataset.column), text)
            .catch(() => {
                error.textContent = "Paste failed. Please retry.";
                error.hidden = false;
            });
    };
    state.focus = event => {
        const cell = event.target.closest("[data-row][data-column]");
        if (cell && grid.contains(cell)) state.selected = [Number(cell.dataset.row), Number(cell.dataset.column)];
    };
    state.key = event => {
        if (event.key !== "F8" || event.altKey || event.ctrlKey || event.metaKey) return;
        event.preventDefault();
        receiver.invokeMethodAsync("NavigateShortcutAsync", event.shiftKey).catch(() => {
            const error = grid.querySelector("[data-paste-error]");
            error.textContent = "Issue navigation failed. Please retry.";
            error.hidden = false;
        });
    };
    grid.addEventListener("paste", state.paste);
    grid.addEventListener("focusin", state.focus);
    state.page.addEventListener("keydown", state.key);
    handlers.set(grid, state);
}

export function detach(grid) {
    const state = handlers.get(grid);
    if (state) {
        grid.removeEventListener("paste", state.paste);
        grid.removeEventListener("focusin", state.focus);
        state.page.removeEventListener("keydown", state.key);
    }
    handlers.delete(grid);
}

export function selection(grid) {
    return handlers.get(grid)?.selected ?? [];
}

export async function focusCell(grid, row, column, position) {
    const selector = `td[data-row="${row}"][data-column="${column}"]`;
    for (let attempt = 0; attempt < 20; attempt++) {
        const cell = grid.querySelector(selector);
        if (cell) {
            const target = cell.querySelector("input, select, button") ?? cell;
            target.focus({ preventScroll: true });
            target.scrollIntoView({ block: "nearest", inline: "nearest" });
            await new Promise(resolve => setTimeout(resolve, 100));
            if (target.isConnected && document.activeElement === target) return true;
            continue;
        }
        const rendered = grid.querySelector("tr[data-position]");
        if (!rendered) return false;
        const distance = (position - Number(rendered.dataset.position)) * rendered.getBoundingClientRect().height;
        const scroller = scrollParent(rendered);
        if (scroller) scroller.scrollBy({ top: distance, behavior: "instant" });
        else window.scrollBy({ top: distance, behavior: "instant" });
        await new Promise(resolve => setTimeout(resolve, 100));
    }
    return false;
}

function scrollParent(element) {
    for (let parent = element.parentElement; parent; parent = parent.parentElement) {
        const overflow = getComputedStyle(parent).overflowY;
        if ((overflow === "auto" || overflow === "scroll") && parent.scrollHeight > parent.clientHeight)
            return parent;
    }
    return null;
}
