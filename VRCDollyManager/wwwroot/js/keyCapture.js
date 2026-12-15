// WebView2's keyCode is the Windows virtual-key code, whatever the keyboard layout.
Blazor.registerCustomEventType('keycapture', {
    browserEventName: 'keydown',
    createEventArgs: (event) => ({
        keyCode: event.keyCode,
        ctrlKey: event.ctrlKey,
        altKey: event.altKey,
        shiftKey: event.shiftKey
    })
});
