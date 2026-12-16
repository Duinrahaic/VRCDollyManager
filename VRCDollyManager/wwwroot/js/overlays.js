window.Overlays = {
    openMenuAt: function (menu, x, y) {
        if (!menu.matches(':popover-open')) menu.showPopover();
        menu.style.left = Math.max(8, Math.min(x, innerWidth - menu.offsetWidth - 8)) + 'px';
        menu.style.top = Math.max(8, Math.min(y, innerHeight - menu.offsetHeight - 8)) + 'px';
    },

    // Below the button, or above it when there is no room
    openMenuBy: function (menu, button) {
        const rect = button.getBoundingClientRect();
        this.openMenuAt(menu, rect.left, rect.bottom + 4);
        if (menu.getBoundingClientRect().top < rect.bottom) menu.style.top = Math.max(8, rect.top - menu.offsetHeight - 4) + 'px';
    },

    openDialog: function (dialog) {
        if (!dialog.open) dialog.showModal();
    }
};

document.addEventListener('click', (event) => {
    // Choosing an item closes its menu, unless the item still has something to show
    const item = event.target.closest('[popover] button:not([data-keep-open])');
    if (item) item.closest('[popover]').hidePopover();

    // The backdrop belongs to the dialog itself; everything else is inside it
    if (event.target instanceof HTMLDialogElement) event.target.close();
});
