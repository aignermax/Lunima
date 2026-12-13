import { dotnet } from './_framework/dotnet.js'

// iOS Safari ignores user-scalable=no and zooms the page on its own pinch events; the editor
// zooms the canvas instead. Other browsers never fire these events.
for (const type of ['gesturestart', 'gesturechange']) {
    document.addEventListener(type, event => event.preventDefault(), { passive: false });
}

const runtime = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArgumentsFromQuery()
    .create();

const config = runtime.getConfig();
await runtime.runMain(config.mainAssemblyName, [globalThis.location.href]);
