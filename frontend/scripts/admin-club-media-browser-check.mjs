import assert from 'node:assert/strict';
import path from 'node:path';
import { isolateMediaEditorReload } from './admin-media-editor-reload.mjs';

// Exercise the real editor, picker, and controller against disposable browser fixtures.
// The PostgreSQL + HTTP integration suite separately verifies real grants and publication.
export async function verifyAdminClubMedia(browser, base, artifacts) {
  assert.match(base, /^http:\/\/127\.0\.0\.1:\d+$/);
  const results = [];
  for (const [viewport, width, height] of [['desktop', 1440, 900], ['phone', 390, 844]]) {
    const context = await browser.newContext({ viewport: { width, height }, locale: 'el-GR',
      reducedMotion: 'reduce', serviceWorkers: 'block' });
    try {
      const page = await context.newPage();
      await isolateMediaEditorReload(page);
      const organization = 'lefteria_fc';
      const user = { id: '10000000-0000-4000-8000-000000000001', username: 'fixture-manager',
        name: 'Δοκιμαστικός διαχειριστής', role: 'manager', permissions: ['settings:read', 'settings:write'],
        organizations: [{ id: organization, name: 'Λευτεριά FC' }] };
      let profile = { version: 3, club: { id: 'fixture-club', organization_id: organization,
        name: 'Δοκιμαστικός σύλλογος', logo_url: null, stadium_image_url: null, social_links: {} } };
      const slots = [
        { slot: 'logo', field: 'logo_url', alt: 'Δοκιμαστικό έμβλημα', hint: '1200 × 1200 px', width: 128, height: 128 },
        { slot: 'stadium', field: 'stadium_image_url', alt: 'Δοκιμαστικό γήπεδο', hint: '1920 × 1080 px', width: 256, height: 144 }
      ];
      for (const [index, item] of slots.entries()) {
        item.asset = '20000000-0000-4000-8000-00000000000' + index;
        item.url = '/api/media/' + item.asset + '/original';
        const png = await page.evaluate(({ width, height }) => {
          const canvas = document.createElement('canvas');
          canvas.width = width;
          canvas.height = height;
          const ctx = canvas.getContext('2d');
          ctx.fillStyle = width === height ? '#181818' : '#226646';
          ctx.fillRect(0, 0, width, height);
          ctx.strokeStyle = width === height ? '#f5bc40' : 'white';
          ctx.lineWidth = 3;
          ctx.strokeRect(10, 10, width - 20, height - 20);
          ctx.beginPath();
          ctx.arc(width / 2, height / 2, 27, 0, 2 * Math.PI);
          ctx.stroke();
          return canvas.toDataURL().split(',')[1];
        }, item);
        item.bytes = Buffer.from(png, 'base64');
      }

      const errors = [], uploads = [], requests = [], screenshots = [];
      let saves = 0;
      page.on('pageerror', error => errors.push(error.message));
      page.on('console', message => { if (message.type() === 'error') errors.push(message.text()); });
      page.on('requestfailed', request => errors.push(request.url() + ' ' + request.failure()?.errorText));
      page.on('response', response => {
        const url = new URL(response.url());
        if (response.status() >= 400) errors.push(url.pathname + ' ' + response.status());
        if (url.pathname.startsWith('/api/')) requests.push([response.request().method(), url.pathname, response.status()]);
      });
      await page.route('**/*', async route => {
        const request = route.request(), url = new URL(request.url()), method = request.method();
        const pathname = url.pathname;
        try {
          assert.equal(url.origin, base);
          if (!pathname.startsWith('/api/')) return route.continue();
          const sendImage = body => route.fulfill({ contentType: 'image/png', body, headers: { 'cache-control': 'private, no-store' } });
          if (method === 'GET') {
            if (pathname === '/api/admin/auth/me')
              return route.fulfill({ json: { user, expires_at: '2090-01-01T00:00:00Z' } });
            if (pathname === '/api/admin/auth/profile/photo') return sendImage(slots[0].bytes);
            const image = slots.find(item => item.url === pathname);
            if (image && uploads.includes(image.slot)) return sendImage(image.bytes);
          }
          assert.deepEqual([...url.searchParams], [['organization_id', organization]]);
          if (method === 'GET' && pathname === '/api/admin/club') return route.fulfill({ json: profile });
          const headers = request.headers();
          assert.equal(headers['x-lefteria-admin'], '1');
          if (method === 'POST') {
            const item = slots[uploads.length];
            assert.equal(pathname, '/api/admin/club/media/' + item.slot);
            assert.match(headers['idempotency-key'], /^[0-9a-f-]{36}$/);
            const form = await new Response(request.postDataBuffer(), { headers }).formData();
            assert.deepEqual([...form.keys()], ['alt', 'file']);
            assert.equal(form.get('alt'), item.alt);
            assert.deepEqual(Buffer.from(await form.get('file').arrayBuffer()), item.bytes);
            uploads.push(item.slot);
            return route.fulfill({ json: { asset_id: item.asset, url: item.url, variant: 'original',
              content_type: 'image/png', width: item.width, height: item.height } });
          }
          assert.equal(method, 'PUT');
          assert.equal(pathname, '/api/admin/club');
          const { expected_version, club } = request.postDataJSON();
          assert.equal(expected_version, profile.version);
          assert.deepEqual(uploads, ['logo', 'stadium']);
          for (const item of slots) assert.equal(club[item.field], item.url);
          profile = { version: expected_version + 1, club: { ...profile.club, ...club } };
          saves++;
          return route.fulfill({ json: profile });
        } catch (error) {
          errors.push(error.message);
          return route.fulfill({ status: 500, json: { code: 'unexpected_fixture_request' } });
        }
      });

      const images = page.locator('#club-images');
      const checkPreview = async item => {
        const image = images.locator('img[src="' + item.url + '"]');
        await image.waitFor();
        await image.evaluate(element => element.decode());
        assert.deepEqual(await image.evaluate(el => [el.naturalWidth, el.naturalHeight, getComputedStyle(el).objectFit]),
          [item.width, item.height, 'contain']);
        assert.equal(await page.getByTestId('club-' + item.field).inputValue(), item.url);
      };
      const capture = async stage => {
        await page.evaluate(() => document.fonts.ready);
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 2),
          'Club editor overflows ' + viewport);
        if (!artifacts) return;
        // Keep sticky navigation and save actions in their actual viewport positions.
        // The narrow layout stacks the two fields, so record each separately.
        for (const item of viewport === 'phone' ? slots : [slots[0]]) {
          await page.getByTestId('club-' + item.field).evaluate(input => {
            const top = input.getBoundingClientRect().top + window.scrollY;
            window.scrollTo({ top: top - 126, behavior: 'instant' });
          });
          const suffix = item.slot === 'logo' ? '' : '-stadium';
          const name = 'club-media-' + stage + '-' + viewport + suffix + '.png';
          await page.screenshot({ path: path.join(artifacts, name), animations: 'disabled' });
          screenshots.push(name);
        }
      };
      await page.goto(base + '/admin/club', { waitUntil: 'domcontentloaded' });
      await page.getByTestId('club-edit').click();
      for (const [index, item] of slots.entries()) {
        const picker = images.getByTestId('image-file-picker').nth(index);
        const input = picker.locator('input[type=file]');
        assert.equal(await input.isDisabled(), true);
        assert.ok((await picker.innerText()).includes(item.hint));
        await page.locator('#club-image-alt-' + item.field).fill(item.alt);
        await input.setInputFiles({ name: item.slot + '.png', mimeType: 'image/png', buffer: item.bytes });
        await picker.locator('img[src^="blob:"]').waitFor();
        assert.equal(uploads.length, index);
        await picker.getByRole('button', { name: 'Μεταφόρτωση εικόνας' }).click();
        await checkPreview(item);
        assert.equal(saves, 0, 'Staging must not publish the profile');
      }
      await capture('staged');
      await page.getByTestId('club-save').click();
      await page.getByTestId('club-saved').waitFor();
      await page.reload({ waitUntil: 'domcontentloaded' });
      await page.getByTestId('club-edit').waitFor();
      for (const item of slots) await checkPreview(item);
      assert.equal(saves, 1);
      await capture('saved');
      assert.deepEqual(errors, []);
      results.push({ viewport, role: user.role, path: new URL(page.url()).pathname, uploads, saves, requests, screenshots });
    } finally { await context.close(); }
  }
  return results;
}
