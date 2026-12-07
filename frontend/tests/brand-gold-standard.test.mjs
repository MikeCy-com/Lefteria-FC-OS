import test from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const frontend = resolve(import.meta.dirname, '../src');
const backend = resolve(import.meta.dirname, '../../backend/src');
const sql = resolve(import.meta.dirname, '../../ops/postgres');
const activeTypes = /\.(?:svelte|css|ts|js|cs|sql)$/i;
const forbidden = /#f5a623(?:[0-9a-f]{2})?|\b245\s*,\s*166\s*,\s*35\b|\b245\s+166\s+35\b/i;

function scan(root, results = []) {
  for (const item of readdirSync(root, { withFileTypes: true })) {
    const path = join(root, item.name);
    if (item.isDirectory()) {
      // Historic EF migrations are append-only evidence of their original
      // schema; the new migration changes active database defaults.
      if (path === join(backend, 'LefteriaFc.Infrastructure', 'Persistence', 'Migrations')) continue;
      scan(path, results);
    } else if (item.isFile() && activeTypes.test(path)) {
      // The original phone application's accent is local to its compact theme.
      const source = readFileSync(path, 'utf8');
      const text = path === join(frontend, 'lib/mobile/components/mobile-theme.css')
        ? source.replace(/(@media \(max-width: 1023px\)\s*\{\s*\.lf-mobile-theme\s*\{[^}]*?)--lf-accent: #f5a623;/, '$1')
        : source;
      if (forbidden.test(text)) results.push(path);
    }
  }
  return results;
}

test('active source excludes the retired gold and preserves existing document and stored defaults', () => {
  assert.deepEqual([...scan(frontend), ...scan(backend), ...scan(sql)], [],
    'Retired #f5a623 or its RGB equivalent remains in active source.');
  const birthdayMigration = readFileSync(join(backend, 'LefteriaFc.Infrastructure/Persistence/Migrations/20261114193000_BrandGoldAccent.cs'), 'utf8');
  const invoice = readFileSync(join(backend, 'LefteriaFc.Api/Payabl/AcademyInvoicePdf.cs'), 'utf8');
  assert.match(birthdayMigration, /ALTER COLUMN background_color SET DEFAULT '#F6BB38'/);
  assert.match(birthdayMigration, /ELSE '#F6BB38' END/);
  assert.ok(invoice.includes('Gold = Color(246,187,56)'));
});

test('the installed member app uses the same launch color as the web shell', () => {
  const styles = readFileSync(join(frontend, 'routes/app.css'), 'utf8');
  const layout = readFileSync(join(frontend, 'routes/+layout.svelte'), 'utf8');
  const manifest = JSON.parse(readFileSync(join(frontend, '../static/manifest.webmanifest'), 'utf8'));
  const launchColor = styles.match(/--club-ink:\s*(#[\da-f]{6})/i)?.[1];
  assert.equal(launchColor, '#080808');
  assert.match(styles, /--club-paper:\s*#ffffff/);
  assert.match(styles, /--club-accent:\s*#f6bb38/);
  assert.equal(manifest.theme_color, launchColor);
  assert.equal(manifest.background_color, launchColor);
  assert.ok(layout.includes(launchColor));
  assert.equal(manifest.start_url, '/app');
});
