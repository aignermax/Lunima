// Boots the published web app in headless Chrome and checks that it started cleanly.
//
// Usage: node smoke_web_app.mjs <url> <screenshot.png> [timeoutSeconds]
//
// Passes when the app logs "[Lunima] Ready: editor shell rendered with N bundled PDKs." (N > 0)
// and "[Lunima] Examples ready: M example files." (M > 0), and nothing is written to the browser's
// error console: no page error, unhandled .NET exception, error-console error or failed request.
// Driven by run_web.py --smoke.
import puppeteer from 'puppeteer-core';

const [url, screenshot, timeoutText = '180'] = process.argv.slice(2);
if (!url || !screenshot) {
  console.error('usage: node smoke_web_app.mjs <url> <screenshot.png> [timeoutSeconds]');
  process.exit(2);
}
const SETTLE_MS = 5000;
const READY = /\[Lunima\] Ready: editor shell rendered with (\d+) bundled PDKs\./;
const EXAMPLES = /\[Lunima\] Examples ready: (\d+) example files\./;
// Without a GPU, Skia falls back from WebGL to software rendering and says so on stderr.
const BENIGN_ERRORS = [/render target/i, /WebGL/i];
const chrome = process.env.CHROME_PATH || '/usr/bin/google-chrome';
const viewportWidth = Number(process.env.LUNIMA_SMOKE_WIDTH || 1600);

const browser = await puppeteer.launch({
  executablePath: chrome,
  headless: true,
  args: ['--no-sandbox', `--window-size=${viewportWidth},1000`, '--force-device-scale-factor=1'],
  defaultViewport: { width: viewportWidth, height: 1000 },
});
const failures = [];
let started = null;
let examples = null;
const page = await browser.newPage();
page.on('console', message => {
  const text = message.text();
  console.log(`[${message.type()}] ${text}`.slice(0, 2000));
  const match = READY.exec(text);
  if (match) started = Number(match[1]);
  const examplesMatch = EXAMPLES.exec(text);
  if (examplesMatch) examples = Number(examplesMatch[1]);
  if (message.type() === 'error' && !BENIGN_ERRORS.some(pattern => pattern.test(text))) failures.push(text);
});
page.on('pageerror', error => failures.push(`page error: ${error.stack || error.message}`));
page.on('requestfailed', request => failures.push(`request failed: ${request.url()} ${request.failure()?.errorText}`));
page.on('response', response => {
  if (response.status() >= 400) failures.push(`HTTP ${response.status()}: ${response.url()}`);
});

const deadline = Date.now() + Number(timeoutText) * 1000;
await page.goto(url, { waitUntil: 'load', timeout: Number(timeoutText) * 1000 });
while ((started === null || examples === null) && failures.length === 0 && Date.now() < deadline)
  await new Promise(resolve => setTimeout(resolve, 250));
// Startup work that runs after the first frame (library load, layout) gets a moment to fail.
await new Promise(resolve => setTimeout(resolve, SETTLE_MS));
await page.screenshot({ path: screenshot });
await browser.close();

if (started === null && failures.length === 0) failures.push(`no ready signal within ${timeoutText} s`);
if (started === 0) failures.push('no bundled PDKs were installed');
if (started !== null && examples === null && failures.length === 0) failures.push(`no examples within ${timeoutText} s`);
if (examples === 0) failures.push('no example designs were loaded');
if (failures.length > 0) {
  console.error(`\nWeb app smoke FAILED:\n  ${failures.join('\n  ')}`);
  process.exit(1);
}
console.log(`\nWeb app smoke passed: editor rendered with ${started} bundled PDKs and ${examples} example files (screenshot: ${screenshot}).`);
