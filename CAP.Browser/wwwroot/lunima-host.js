// Browser services for the Lunima web app, imported by BrowserInterop (JSHost.ImportAsync).

/** Offers `view` (a .NET memory view) to the user as a file download named `name`. */
export function downloadFile(name, mimeType, view) {
    const bytes = view.slice(); // copy out of the .NET heap before the view goes stale
    const url = URL.createObjectURL(new Blob([bytes], { type: mimeType }));
    const link = document.createElement('a');
    link.href = url;
    link.download = name;
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 60000);
}

/** Opens `url` in a new tab without giving it access to this page. */
export function openUrl(url) {
    globalThis.open(url, '_blank', 'noopener');
}
