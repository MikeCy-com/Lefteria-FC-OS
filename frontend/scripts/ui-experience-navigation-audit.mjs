/** Actual /admin and /app routes with isolated synthetic API identities.
 * This verifies UI navigation, not production credentials or backend authorization.
 * The existing authentication/authorization and full browser suites remain required.
 */
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdir, writeFile } from 'node:fs/promises';
import { createServer } from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { setTimeout as delay } from 'node:timers/promises';
import { chromium } from 'playwright';

const frontend = fileURLToPath(new URL('../', import.meta.url));
const artifacts = process.env.LEFTERIA_UI_ARTIFACTS;
assert.ok(artifacts, 'Set LEFTERIA_UI_ARTIFACTS to an isolated evidence directory.');
const adminOnly = process.argv.includes('--admin-only');
const mobileOnly = process.argv.includes('--mobile-only');
const actionsOnly = process.argv.includes('--actions-only');
assert.ok([adminOnly,mobileOnly,actionsOnly].filter(Boolean).length<=1, 'Choose one isolated scope, or none for the combined gate.');
const results = [], failures = [];
let server, browser, logs = '';

try {
  await mkdir(artifacts, { recursive: true });
  const probe = createServer();
  probe.listen(0, '127.0.0.1');
  await once(probe, 'listening');
  const port = probe.address().port;
  await new Promise((resolve, reject) => probe.close(error => error ? reject(error) : resolve()));
  const origin = 'http://127.0.0.1:' + port;
  server = spawn(process.execPath,
    ['node_modules/vite/bin/vite.js', '--host', '127.0.0.1', '--port', String(port), '--strictPort'], {
      cwd: frontend, stdio: ['ignore', 'pipe', 'pipe'], windowsHide: true,
      env: { ...process.env, INTERNAL_API_ORIGIN: 'http://127.0.0.1:1', HOST: '127.0.0.1' }
    });
  server.on('error', error => { logs += String(error); });
  for (const stream of [server.stdout, server.stderr])
    stream.on('data', chunk => { logs = (logs + chunk.toString()).slice(-12000); });
  let ready = false;
  const deadline = Date.now() + 120_000;
  while (Date.now() < deadline) {
    assert.equal(server.exitCode, null, 'Isolated Vite server stopped: ' + logs);
    try {
      const response = await fetch(origin + (adminOnly||actionsOnly ? '/admin/login' : '/app'),
        { signal: AbortSignal.timeout(60_000) });
      if (response.ok) { ready = true; break; }
    } catch { /* Wait for the isolated development server and first compilation. */ }
    await delay(250);
  }
  assert.ok(ready, 'Isolated routes did not start: ' + logs);
  browser = await chromium.launch({ headless: true,
    ...(process.env.LEFTERIA_UI_BROWSER_EXECUTABLE
      ? { executablePath: process.env.LEFTERIA_UI_BROWSER_EXECUTABLE } : {}) });
  if (!mobileOnly&&!actionsOnly) {
    try {
      const { verifyAdminNavigation } = await import('./admin-navigation-browser-check.mjs');
      results.push({ surface: 'admin', ...await verifyAdminNavigation(browser, origin, artifacts) });
    } catch (error) { failures.push('Admin navigation: ' + (error.stack || error.message)); }
  }
  if (!adminOnly&&!actionsOnly) {
    try {
      const { verifyMobileNavigation } = await import('./mobile-navigation-browser-check.mjs');
      results.push({ surface: 'app', ...await verifyMobileNavigation(browser, origin, artifacts) });
    } catch (error) { failures.push('App navigation: ' + (error.stack || error.message)); }
  }
  if (!mobileOnly) {
    try {
      const { verifyRecordActions } = await import('./record-actions-browser-check.mjs');
      results.push({ surface: 'record-actions', ...await verifyRecordActions(browser, origin, artifacts) });
    } catch (error) { failures.push('Record actions: ' + (error.stack || error.message)); }
  }
  await writeFile(path.join(artifacts, 'experience-navigation-report.json'), JSON.stringify({
    kind: 'actual-routes-with-synthetic-api-identities', results, failures
  }, null, 2) + '\n');
  console.log(JSON.stringify({ results, failures }));
  assert.equal(failures.length, 0, 'Shared navigation acceptance failed; inspect the evidence.');
} finally {
  await browser?.close();
  if (server && server.exitCode === null) {
    const stopped = once(server, 'exit');
    server.kill('SIGTERM');
    await Promise.race([stopped, delay(3000).then(() => server.kill('SIGKILL'))]);
  }
  await writeFile(path.join(artifacts, 'experience-navigation-server.log'), logs);
}
