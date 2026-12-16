window.initAppDropMonitoring = function(dotNetHelper) {
    const appElement = document.getElementById('app');

    if (!appElement) {
        console.error("Element with id 'app' not found.");
        return;
    }

    const overlay = document.getElementById('fileDrop');
    appElement.addEventListener('dragenter', (event) => {
        if (event.dataTransfer.types.includes('Files')) overlay.style.display = 'flex';
    });
    overlay.addEventListener('dragleave', () => overlay.style.display = 'none');

    appElement.addEventListener('dragover', (event) => {
        event.preventDefault(); // Prevent default to allow drop
    });

    appElement.addEventListener('drop', async (event) => {
        event.preventDefault();
        overlay.style.display = 'none';

        if (event.dataTransfer.files.length > 0) {
            const file = event.dataTransfer.files[0];
            // Null when it can't be read, e.g. a folder
            const fileContent = await file.text().catch(() => null);
            console.debug("File content:", fileContent);

            // Send serialized file content to Blazor
            await dotNetHelper.invokeMethodAsync("OnFileDropped", file.name, fileContent);
        }
    });
};