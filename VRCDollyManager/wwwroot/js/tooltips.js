// Shows a button's label, or an element's data-tip, unless that text is already readable on it.
// data-tip-side="right" on a container puts its tooltips beside it instead of below.
(() => {
    const DELAY = 350;
    const GAP = 6;
    const EDGE = 8;
    const SELECTOR = '[data-tip], button[aria-label], [role="img"][aria-label]';

    const tooltip = document.createElement('div');
    tooltip.className = 'tooltip';
    tooltip.popover = 'manual'; // In the top layer, so it also shows over menus and Settings
    tooltip.ariaHidden = 'true'; // The elements carry their own labels

    let target = null;
    let timer = 0;
    let hiddenAt = -Infinity;

    const getText = (element) => element.dataset.tip ?? element.ariaLabel;

    const isReadable = (element) =>
        element.innerText?.trim() === getText(element) && element.scrollWidth <= element.clientWidth;

    const clamp = (value, size, available) => Math.max(EDGE, Math.min(value, available - size - EDGE));

    function show() {
        if (!target.isConnected || isReadable(target)) return;
        tooltip.textContent = getText(target);
        document.body.append(tooltip);
        tooltip.showPopover();

        const rect = target.getBoundingClientRect();
        const { offsetWidth: width, offsetHeight: height } = tooltip;
        let left = rect.left + (rect.width - width) / 2;
        let top = rect.bottom + GAP;
        if (target.closest('[data-tip-side="right"]')) {
            left = rect.right + GAP;
            top = rect.top + (rect.height - height) / 2;
        } else if (top + height > innerHeight - EDGE) {
            top = rect.top - height - GAP;
        }
        tooltip.style.left = clamp(left, width, innerWidth) + 'px';
        tooltip.style.top = clamp(top, height, innerHeight) + 'px';
    }

    function hide() {
        clearTimeout(timer);
        if (!tooltip.isConnected) return;
        tooltip.remove();
        hiddenAt = performance.now();
    }

    function setTarget(element) {
        if (element === target) return;
        hide();
        target = element;
        // Going from one button to the next doesn't wait again
        if (target) timer = setTimeout(show, performance.now() - hiddenAt < DELAY ? 0 : DELAY);
    }

    document.addEventListener('pointerover', (event) => setTarget(event.target.closest(SELECTOR)));
    document.documentElement.addEventListener('pointerleave', () => setTarget(null));
    document.addEventListener('focusin', (event) => {
        if (event.target.matches(SELECTOR) && event.target.matches(':focus-visible')) setTarget(event.target);
    });
    document.addEventListener('focusout', () => setTarget(null));

    // Using the button, or moving it, puts the tooltip away until the next visit
    for (const type of ['pointerdown', 'keydown', 'scroll', 'wheel']) document.addEventListener(type, hide, { capture: true, passive: true });
    window.addEventListener('blur', hide);
    window.addEventListener('resize', hide);
})();
