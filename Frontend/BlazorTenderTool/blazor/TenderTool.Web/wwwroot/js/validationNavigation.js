export function focusTarget(form, path, itemId) {
    const matches = Array.from(document.querySelectorAll("[data-validation-form][data-validation-path]"))
        .filter(element => element.dataset.validationForm === form
            && element.dataset.validationPath === path
            && (element.dataset.validationItem ?? null) === itemId
            && !element.disabled);
    if (matches.length !== 1) return false;
    const target = matches[0];
    for (let parent = target.parentElement; parent; parent = parent.parentElement) {
        if (parent instanceof HTMLDetailsElement) parent.open = true;
    }

    target.scrollIntoView({ block: "center", inline: "nearest" });
    target.focus({ preventScroll: true });
    return document.activeElement === target;
}

export function focusTargetWhenReady(form, path, itemId, route, navigating) {
    const status = document.querySelector("[data-validation-navigation-status]");
    if (status) {
        status.textContent = "";
        status.hidden = true;
    }
    if (route === null) return focusTarget(form, path, itemId);
    return new Promise(resolve => {
        let routeFocused = !navigating;
        let focusing = false;
        const observer = new MutationObserver(tryFocus);
        const timer = setTimeout(() => finish(false), 5000);
        function finish(result) {
            clearTimeout(timer);
            observer.disconnect();
            document.removeEventListener("focusin", tryFocus);
            if (!result && status) {
                status.textContent = "The affected field is not currently available.";
                status.hidden = false;
            }
            resolve(result);
        }
        function tryFocus() {
            if (window.location.pathname !== route) return;
            if (document.activeElement?.matches("h1")) routeFocused = true;
            if (!routeFocused || focusing) return;
            focusing = true;
            const focused = focusTarget(form, path, itemId);
            focusing = false;
            if (focused) finish(true);
        }
        document.addEventListener("focusin", tryFocus);
        observer.observe(document.documentElement, { childList: true, subtree: true, attributes: true });
        tryFocus();
    });
}
