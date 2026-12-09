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

// ---- Open in Lunima Desktop -------------------------------------------------------------------
// Browsers say neither whether an external link (lunima://) was handled nor whether an app is
// installed. The page losing focus (the browser's "open with" prompt, then the app) is the only
// signal; no focus change within the grace period means "probably not installed".
const DESKTOP_GRACE_MS = 2500;
const DESKTOP_LATE_MS = 60000;

/** The visitor's operating system: windows, macos, linux or other (phones, tablets). */
export function clientPlatform() {
    const agent = (navigator.userAgent || '').toLowerCase();
    const platform = (navigator.userAgentData?.platform || navigator.platform || agent).toLowerCase();
    if (/android|iphone|ipad|ipod/.test(agent) || navigator.maxTouchPoints > 1 && platform.includes('mac')) {
        return 'other';
    }
    if (platform.includes('win')) return 'windows';
    if (platform.includes('mac')) return 'macos';
    if (platform.includes('linux') || platform.includes('x11')) return 'linux';
    return 'other';
}

/**
 * Opens `url` with the system, after writing `clipboardText` (a long design travels there; null
 * for none). Call while a click is handled. `onOutcome` gets 'opened', 'not-detected' or
 * 'clipboard-failed', and later 'opened' once more if the app takes the focus late.
 */
export function launchExternal(url, clipboardText, onOutcome) {
    if (!clipboardText) {
        watchFocus(onOutcome);
        openExternal(url);
        return;
    }
    if (!navigator.clipboard?.writeText) {
        onOutcome('clipboard-failed');
        return;
    }
    // Launch only once the clipboard holds the design: the app reads it as soon as it starts.
    navigator.clipboard.writeText(clipboardText).then(
        () => {
            watchFocus(onOutcome);
            openExternal(url);
        },
        () => onOutcome('clipboard-failed'));
}

function openExternal(url) {
    if (navigator.userAgentData) {
        // Chromium: a top-level navigation to an external scheme shows "Open Lunima?" and stays here.
        globalThis.location.href = url;
        return;
    }
    // Firefox and Safari show an error page for an unknown scheme at the top level; a hidden
    // frame fails quietly when Lunima Desktop is missing.
    const frame = document.createElement('iframe');
    frame.style.display = 'none';
    frame.src = url;
    document.body.appendChild(frame);
    setTimeout(() => frame.remove(), DESKTOP_LATE_MS);
}

function watchFocus(onOutcome) {
    let opened = false;
    const left = () => {
        if (opened || (document.visibilityState !== 'hidden' && document.hasFocus())) return;
        opened = true;
        stop();
        onOutcome('opened');
    };
    const grace = setTimeout(() => {
        if (!opened) onOutcome('not-detected');
    }, DESKTOP_GRACE_MS);
    const late = setTimeout(() => stop(), DESKTOP_LATE_MS);
    function stop() {
        clearTimeout(grace);
        clearTimeout(late);
        globalThis.removeEventListener('blur', left);
        document.removeEventListener('visibilitychange', left);
    }
    globalThis.addEventListener('blur', left);
    document.addEventListener('visibilitychange', left);
}
