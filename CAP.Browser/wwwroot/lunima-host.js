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

/** The page's base address; the published example designs are fetched relative to it. */
export function baseUrl() {
    return document.baseURI;
}

/** A value from local storage, or null when absent or when storage is blocked. */
export function loadSetting(key) {
    try {
        return globalThis.localStorage.getItem(key);
    } catch {
        return null;
    }
}

/** Stores a value in local storage. Throws when storage is full or blocked. */
export function saveSetting(key, value) {
    globalThis.localStorage.setItem(key, value);
}

/** Calls back when the page is hidden, reloaded or closed: the last moment to store state. */
export function onPageHide(callback) {
    globalThis.addEventListener('pagehide', () => callback());
    document.addEventListener('visibilitychange', () => {
        if (document.visibilityState === 'hidden') {
            callback();
        }
    });
}

/** The page's full address; a share link carries its design in the fragment. */
export function pageUrl() {
    return globalThis.location.href;
}
