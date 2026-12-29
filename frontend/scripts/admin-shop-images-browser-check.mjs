import assert from 'node:assert/strict';
import path from 'node:path';
import { isolateMediaEditorReload } from './admin-media-editor-reload.mjs';

// Exercise the real editor, generated client and file picker against a disposable catalog.
// The HTTP integration suite covers the corresponding database grants and publication.
export async function verifyAdminShopImages(browser, base, artifacts) {
  assert.match(base, /^http:\/\/127\.0\.0\.1:\d+$/);
  const results = [];
  for (const [viewport, width, height] of [['desktop', 1440, 900], ['tablet', 820, 1180], ['phone', 390, 844]]) {
    const context = await browser.newContext({ viewport: { width, height }, locale: 'el-GR',
      reducedMotion: 'reduce', serviceWorkers: 'block' });
    try {
      const page = await context.newPage();
      await isolateMediaEditorReload(page);
      const club = 'lefteria_fc', academy = 'lefteria_fc_academy';
      let organization = club;
      const label = () => organization === club ? 'Πρώτη ομάδα' : 'Ακαδημία';
      const user = { id: '10000000-0000-4000-8000-000000000001', username: 'fixture-manager',
        name: 'Δοκιμαστικός διαχειριστής', role: 'manager', permissions: ['shop:read', 'shop:write'],
        organizations: [{ id: club, name: 'Λευτεριά FC' }, { id: academy, name: 'Ακαδημία' }] };
      let product = { id: 'φανέλα.1', name: 'Δοκιμαστική φανέλα', version: 0,
        has_override: false, image_url: null, imported_image_url: null };
      const products = { [club]: product, [academy]: { ...product } };
      const unsupported = ['a/b', 'a\\b', '.', '..'].map((id, i) => ({ ...product, id, name: 'Μόνο ανάγνωση ' + i }));
      let envelope;
      const root = '/api/admin/website/shop-products';
      const mediaPath = root + '/' + encodeURIComponent(product.id) + '/media';
      const savePath = root + '/' + encodeURIComponent(product.id) + '/image';
      const images = [];
      for (const [index, color] of ['#227843', '#e7aa3f', '#a53838', '#255082', '#7726ab'].entries()) {
        const png = await page.evaluate(fill => {
          const canvas = document.createElement('canvas');
          canvas.width = canvas.height = 144;
          const ctx = canvas.getContext('2d');
          ctx.fillStyle = '#f3f2eb';
          ctx.fillRect(0, 0, 144, 144);
          ctx.fillStyle = fill;
          ctx.beginPath();
          for (const [x, y] of [[43, 18], [59, 18], [72, 30], [85, 18], [101, 18], [133, 51],
            [116, 67], [103, 56], [103, 127], [41, 127], [41, 56], [28, 67], [11, 51]]) ctx.lineTo(x, y);
          ctx.fill();
          ctx.fillStyle = 'white';
          ctx.fillRect(41, 70, 62, 9);
          return canvas.toDataURL().split(',')[1];
        }, color);
        const asset = '20000000-0000-4000-8000-00000000000' + index;
        images.push({ asset, url: '/api/media/' + asset + '/original', alt: 'Δοκιμαστική φανέλα ' + (index + 1),
          filename: 'fixture-' + index + '.png', bytes: Buffer.from(png, 'base64') });
      }

      const errors = [], statuses = [], uploads = [], writes = [], screenshots = [];
      let reads = 0, confirmations = 0;
      page.on('pageerror', error => errors.push(error.message));
      page.on('console', message => {
        if (message.type() !== 'error') return;
        const url = message.location().url;
        if (url.startsWith(base + mediaPath + '?') && message.text().includes('503')) return;
        if (url.startsWith(base + savePath + '?') && message.text().includes('409')) return;
        errors.push(message.text());
      });
      page.on('requestfailed', request => errors.push(request.url() + ' ' + request.failure()?.errorText));
      page.on('response', response => {
        if (response.status() >= 400) statuses.push([new URL(response.url()).pathname, response.status()]);
      });
      page.on('dialog', async dialog => {
        if (dialog.type() !== 'confirm') errors.push(dialog.type());
        if (!dialog.message().includes(label())) errors.push('Wrong catalog confirmation');
        confirmations++;
        await dialog.accept();
      });
      await page.route('**/*', async route => {
        const request = route.request(), url = new URL(request.url()), method = request.method();
        try {
          assert.equal(url.origin, base);
          if (!url.pathname.startsWith('/api/')) return route.continue();
          const sendImage = body => route.fulfill({ contentType: 'image/png', body,
            headers: { 'cache-control': 'private, no-store' } });
          if (method === 'GET') {
            if (url.pathname === '/api/admin/auth/me')
              return route.fulfill({ json: { user, expires_at: '2090-01-01T00:00:00Z' } });
            if (url.pathname === '/api/admin/auth/profile/photo') return sendImage(images[0].bytes);
            const image = images.find(item => item.url === url.pathname);
            if (image && uploads.some(upload => upload.image === image && !upload.failed)) {
              assert.equal(image === images[4] ? academy : club, organization);
              return sendImage(image.bytes);
            }
          }
          assert.equal(user.role, 'manager');
          assert.deepEqual([...url.searchParams], [['organization_id', organization]]);
          if (method === 'GET' && url.pathname === root) {
            reads++;
            return route.fulfill({ json: envelope ?? { organization_id: organization, products: organization === club ? [product, ...unsupported] : [product] } });
          }
          const headers = request.headers();
          assert.equal(headers['x-lefteria-admin'], '1');
          if (method === 'POST') {
            assert.equal(url.pathname, mediaPath);
            const key = headers['idempotency-key'], index = uploads.length;
            assert.match(key, /^[0-9a-f-]{36}$/);
            if (index === 3) assert.equal(key, uploads[2].key, 'A retry must reuse the failed attempt');
            else assert.ok(!uploads.some(upload => upload.key === key), 'Fresh attempts require new keys');
            const image = images[[0, 1, 1, 1, 2, 3, 4][index]];
            const form = await new Response(request.postDataBuffer(), { headers }).formData();
            assert.deepEqual([...form.keys()], ['alt', 'file']);
            assert.equal(form.get('alt'), image.alt);
            assert.equal(form.get('file').name, image.filename);
            assert.deepEqual(Buffer.from(await form.get('file').arrayBuffer()), image.bytes);
            const failed = index === 1 || index === 2;
            uploads.push({ key, image, failed });
            if (failed) return route.fulfill({ status: 503, json: { code: 'fixture_unavailable' } });
            const metadata = { content_type: 'image/png', width: 144, height: 144 };
            return route.fulfill({ json: { asset_id: image.asset, url: image.url, variant: 'original', ...metadata,
              variants: [{ name: 'original', ...metadata, bytes: image.bytes.length }] } });
          }
          assert.equal(method, 'PUT');
          assert.equal(url.pathname, savePath);
          assert.equal(confirmations, writes.length + 1);
          const image = [images[1], null, images[2], images[3], images[4]][writes.length];
          const body = request.postDataJSON();
          assert.deepEqual(body, { expected_version: product.version, asset_id: image?.asset ?? null,
            variant: image ? 'original' : null });
          writes.push(body);
          product.version++;
          if (writes.length === 3) return route.fulfill({ status: 409, json: { code: 'shop_image_version_conflict' } });
          product.has_override = !!image;
          product.image_url = image?.url ?? null;
          // A committed write with a mismatched reply must trigger a read, never a repeated write.
          return route.fulfill({ json: { organization_id: organization, product_id: writes.length === 4 ? 'other' : product.id,
            version: product.version, image_url: product.image_url, has_override: product.has_override } });
        } catch (error) {
          errors.push(error.message);
          return route.fulfill({ status: 500, json: { code: 'unexpected_fixture_request' } });
        }
      });

      const editor = page.getByTestId('admin-shop-images');
      const button = name => editor.getByRole('button', { name, exact: true });
      const catalog = editor.locator('header a');
      const checkCatalog = async () => {
        await catalog.waitFor();
        assert.equal(await catalog.getAttribute('href'), '/app?tab=shop&organization_id=' + organization + '&catalog=merchandise');
        assert.equal(await catalog.innerText(), 'Δημόσιος κατάλογος: ' + label());
        assert.equal(await editor.locator('.shop-image-record').count(), 1);
        assert.equal(await editor.getByText(/^Μόνο ανάγνωση /).count(), organization === club ? 4 : 0);
      };
      const select = () => editor.getByRole('button', { name: /Δοκιμαστική φανέλα/ }).click();
      const alt = editor.getByLabel('Περιγραφή νέας εικόνας');
      const picker = editor.getByTestId('image-file-picker');
      const input = picker.locator('input[type=file]');
      const save = button('Αποθήκευση στην ιστοσελίδα');
      const restore = button('Επαναφορά αρχικής εικόνας');
      const capture = async stage => {
        await page.evaluate(() => document.fonts.ready);
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 2),
          'Shop image editor overflows ' + viewport + ' ' + stage);
        if (!artifacts) return;
        await editor.locator('.shop-image-detail').evaluate(panel => {
          window.scrollTo({ top: panel.getBoundingClientRect().bottom + window.scrollY - window.innerHeight + 8,
            behavior: 'instant' });
        });
        const name = 'shop-images-' + stage + '-' + viewport + '.png';
        await page.screenshot({ path: path.join(artifacts, name), animations: 'disabled' });
        screenshots.push(name);
      };
      const preview = async image => {
        const img = editor.locator('.shop-image-preview img[src="' + image.url + '"]');
        await img.waitFor();
        await img.evaluate(element => element.decode());
        assert.deepEqual(await img.evaluate(el => [el.naturalWidth, el.naturalHeight, getComputedStyle(el).objectFit]),
          [144, 144, 'contain']);
      };
      const upload = async image => {
        const before = uploads.length;
        await alt.fill(image.alt);
        await input.setInputFiles({ name: image.filename, mimeType: 'image/png', buffer: image.bytes });
        await picker.locator('img[src^="blob:"]').waitFor();
        assert.equal(uploads.length, before, 'A local preview must not upload');
        await button('Μεταφόρτωση εικόνας').click();
      };
      const locked = async staged => {
        assert.equal(await input.isDisabled(), true);
        assert.equal(await alt.isDisabled(), true);
        assert.equal(await save.isEnabled(), staged);
        assert.equal(await picker.locator('img[src^="blob:"]').count(), 0);
      };
      await page.goto(base + '/admin/shop-images', { waitUntil: 'domcontentloaded' });
      await select();
      await checkCatalog();
      assert.equal(await input.isDisabled(), true);
      await upload(images[0]);
      await preview(images[0]);
      await locked(true);
      await button('Απόρριψη νέας εικόνας').click();
      assert.equal(await alt.inputValue(), '');
      assert.equal(await save.isDisabled(), true);
      assert.equal(await editor.locator('.shop-image-preview img').count(), 0);

      await upload(images[1]);
      await button('Ακύρωση').waitFor();
      await locked(false);
      await button('Ακύρωση').click();
      assert.equal(await alt.isEnabled(), true);
      assert.equal(await save.isDisabled(), true);
      await upload(images[1]);
      await button('Δοκιμή ξανά').click();
      await preview(images[1]);
      await locked(true);
      assert.equal(writes.length, 0, 'Private staging, cancellation and retry must not publish');
      await capture('staged');
      await save.click();
      await restore.waitFor();
      await page.reload({ waitUntil: 'domcontentloaded' });
      await select();
      await checkCatalog();
      await preview(images[1]);
      assert.equal(reads, 2);
      assert.equal(writes.length, 1);
      await capture('saved');
      await restore.click();
      await editor.getByText('Επαναφέρθηκε η αρχική εικόνα στον κατάλογο: Πρώτη ομάδα.').waitFor();
      assert.equal(await editor.locator('.shop-image-preview img').count(), 0);
      assert.equal(await restore.count(), 0);
      await upload(images[2]);
      await preview(images[2]);
      await save.click();
      await editor.getByRole('alert').filter({ hasText: 'άλλαξε από άλλο διαχειριστή' }).waitFor();
      assert.equal(reads, 3);
      assert.equal(await save.isDisabled(), true);
      assert.equal(await editor.locator('.shop-image-preview img').count(), 0);
      await upload(images[3]);
      await preview(images[3]);
      await save.click();
      await editor.getByRole('alert').filter({ hasText: 'δεν επαληθεύτηκε' }).waitFor();
      await preview(images[3]);
      assert.equal(reads, 4);
      assert.equal(await save.isDisabled(), true);
      assert.equal(await restore.isEnabled(), true);
      assert.equal(await alt.inputValue(), '');
      assert.equal(uploads.length, 6);
      assert.equal(writes.length, 4);
      const switchTo = async owner => {
        organization = owner;
        product = products[owner];
        await editor.getByRole('combobox').selectOption(owner);
        await select();
        await checkCatalog();
      };
      await switchTo(academy);
      assert.equal(await editor.locator('.shop-image-preview img').count(), 0);
      await upload(images[4]);
      await preview(images[4]);
      await locked(true);
      assert.equal(writes.length, 4);
      await save.click();
      await editor.getByText('Η νέα εικόνα αποθηκεύτηκε στον κατάλογο: Ακαδημία.').waitFor();
      await preview(images[4]);
      await switchTo(club);
      await preview(images[3]);
      assert.equal(products[club].image_url, images[3].url);
      assert.equal(products[academy].image_url, images[4].url);
      assert.equal(reads, 6);

      const refresh = async (rows, owner = club) => {
        envelope = { organization_id: owner, products: rows };
        const reload = button('Ανανέωση καταλόγου');
        const response = page.waitForResponse(r => new URL(r.url()).pathname === root);
        await reload.click();
        await response;
        await editor.locator('button:enabled').filter({ hasText: 'Ανανέωση καταλόγου' }).waitFor();
        assert.equal(await editor.locator('.shop-image-record').count(), 0);
        assert.equal(await picker.count(), 0);
        assert.equal(await save.count(), 0);
        assert.equal(await restore.count(), 0);
      };
      await refresh(unsupported);
      await editor.getByText('Δεν υπάρχουν προϊόντα με επεξεργάσιμη εικόνα.').waitFor();
      assert.equal(await editor.getByText(/^Μόνο ανάγνωση /).count(), 4);
      await refresh([]);
      await editor.getByText('Ο κατάλογος είναι κενός.').waitFor();
      assert.equal(await editor.getByText(/^Μόνο ανάγνωση /).count(), 0);
      const bad = unsupported[0];
      for (const [rows, owner] of [
        [[product], academy], [[product, bad, bad]], [[product, { ...bad, version: -1 }]],
        [[product, { ...bad, id: 'a/\x80' }]], [[product, { ...bad, id: 'a/ ' }]],
        [[product, ...Array.from({ length: 500 }, (_, i) => ({ ...bad, id: 'a/' + i }))]]
      ]) {
        await refresh(rows, owner);
        await editor.getByRole('alert').filter({ hasText: 'δεν επαληθεύτηκε' }).waitFor();
        assert.equal(await catalog.count(), 0);
        assert.equal(await editor.getByText(/^Μόνο ανάγνωση /).count(), 0);
      }
      const beforeDenial = reads;
      user.role = 'cashier';
      await page.reload({ waitUntil: 'domcontentloaded' });
      await editor.getByRole('alert').filter({ hasText: 'Δεν έχετε πρόσβαση' }).waitFor();
      assert.equal(await picker.count(), 0);
      assert.equal(await save.count(), 0);
      assert.equal(await catalog.count(), 0);
      assert.equal(reads, beforeDenial);
      assert.equal(uploads.length, 7);
      assert.equal(writes.length, 5);
      assert.deepEqual(statuses, [[mediaPath, 503], [mediaPath, 503], [savePath, 409]]);
      assert.deepEqual(errors, []);
      results.push({ viewport, roles: ['manager', 'cashier'], path: new URL(page.url()).pathname,
        reads, uploads: uploads.length, writes: writes.length, screenshots });
    } finally { await context.close(); }
  }
  return results;
}
