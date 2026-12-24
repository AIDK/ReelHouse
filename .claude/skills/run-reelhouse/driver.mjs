// Drives a running Reelhouse (see server.sh) with Playwright: setup/login -> add library -> scan -> screenshots.
// Usage (from repo root): node .claude/skills/run-reelhouse/driver.mjs [outDir]
// Screenshots land in outDir (default /tmp/rh-shots). Exits non-zero if an expected page element is missing.
import { createRequire } from 'node:module';
const { chromium } = createRequire('/opt/node22/lib/node_modules/')('playwright'); // ESM ignores NODE_PATH
import { mkdirSync, writeFileSync } from 'node:fs';

const BASE = 'http://127.0.0.1:7420';
const OUT = process.argv[2] ?? '/tmp/rh-shots';
const USER = 'admin', PASS = 'Correct-Horse-9!battery';
const MEDIA = '/tmp/rh-media/movies';
mkdirSync(OUT, { recursive: true }); mkdirSync(MEDIA, { recursive: true });
for (const f of ['Alpha (2001).mkv', 'Beta (2010).mp4']) writeFileSync(`${MEDIA}/${f}`, 'not really video');

const browser = await chromium.launch();           // pre-installed; no options needed
const page = await (await browser.newContext({ viewport: { width: 1280, height: 800 } })).newPage();
const shot = n => page.screenshot({ path: `${OUT}/${n}.png`, fullPage: true });
// Blazor Interactive Server: wait for the circuit before touching forms, or clicks are lost.
const ready = async () => { await page.waitForLoadState('networkidle'); await page.waitForTimeout(500); };

await page.goto(BASE + '/setup'); await ready();
if (await page.locator('#setup-title').count()) {          // first run only; /setup 404s afterwards
  await page.fill('#setup-user', USER); await page.fill('#setup-password', PASS); await page.fill('#setup-confirm', PASS);
  await shot('1-setup'); await page.click('text=Create administrator'); await ready();
}
if (page.url().includes('/login')) {
  await page.fill('#login-user', USER); await page.fill('#login-password', PASS);
  await page.click('button[type=submit]'); await ready();
}
await shot('2-home');

await page.goto(BASE + '/admin/libraries'); await ready();
await page.fill('#library-name', 'Movies'); await page.selectOption('#library-kind', { label: 'Movies' });
await page.fill('#library-path', MEDIA); await page.click('text=Add library'); await ready();
await page.waitForSelector('button:has-text("Scan")');
await shot('3-libraries');
await page.click('button:has-text("Scan")'); await ready();

await page.goto(BASE + '/admin/scans'); await ready(); await page.waitForTimeout(2000);
await shot('4-scans');
console.log('scans page text:', (await page.locator('main').innerText()).replace(/\s+/g, ' ').slice(0, 400));
await browser.close();
