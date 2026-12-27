import assert from 'node:assert/strict';
import path from 'node:path';

// Keep every API request in the browser fixture. Backend grants and asset isolation
// are checked separately in the PostgreSQL and HTTP integration tests.
export async function verifyAdminPosProductMedia(browser, base, artifacts) {
  assert.match(base, /^http:\/\/127\.0\.0\.1:\d+$/);
  const results = [];
  for (const [viewport, width, height] of [['desktop', 1440, 900], ['tablet', 768, 1024], ['phone', 390, 844]]) {
    const context = await browser.newContext({ viewport: { width, height }, locale: 'el-GR',
      reducedMotion: 'reduce', serviceWorkers: 'block' });
    const errors = [];
    try {
      const page = await context.newPage();
      const organization = 'lefteria_fc';
      const user = { id: '10000000-0000-4000-8000-000000000001', username: 'fixture-manager',
        name: 'Δοκιμαστικός διαχειριστής', role: 'manager', permissions: ['shop:read', 'shop:write'],
        organizations: [{ id: organization, name: 'Λευτεριά FC' }] };
      const category = { id: 'cat_1', name: 'Ρουχισμός', active: true, version: 1 };
      const details = { category_id: category.id, name: 'Φανέλα προπόνησης', active: true, variants: [
        { id: 'variant_1', name: 'S', cost_cents: 435, price_cents: 1599 },
        { id: 'variant-2', name: 'M', cost_cents: 550, price_cents: 1800 }
      ] };
      const product = { ...details, id: 'prod_' + '1'.repeat(32), version: 3, image_url: null };
      const endpoint = '/api/admin/pos/products/' + product.id;
      const images = [];
      for (const [index, color] of ['#226646', '#284783'].entries()) {
        const png = await page.evaluate(fill => {
          const canvas = document.createElement('canvas');
          canvas.width = canvas.height = 144;
          const ctx = canvas.getContext('2d');
          ctx.fillStyle = fill;
          ctx.fill(new Path2D('M50 12 Q72 40 94 12 L138 40 120 68 108 60 108 132 36 132 36 60 24 68 6 40 Z'));
          ctx.fillStyle = 'white';
          ctx.font = 'bold 38px sans-serif';
          ctx.fillText('10', 51, 91);
          return canvas.toDataURL().split(',')[1];
        }, color);
        const asset = '20000000-0000-4000-8000-00000000000' + index;
        images.push({ asset, url: '/api/media/' + asset + '/original', bytes: Buffer.from(png, 'base64'),
          alt: index ? 'Μπλε φανέλα' : 'Πράσινη φανέλα' });
      }
      const [first, second] = images;
      const uploads = [], saves = [], screenshots = [];
      let next = 'unavailable', staged = null, expectedSave;
      page.on('pageerror', error => errors.push(error.message));
      page.on('console', message => {
        if (message.type() === 'error' && !/Failed to load resource.*(?:503|403)/.test(message.text()))
          errors.push(message.text());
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
            if (pathname === '/api/admin/auth/profile/photo') return sendImage(first.bytes);
            const image = images.find(item => item.url === pathname);
            if (image && (image === staged || product.image_url === image.url)) return sendImage(image.bytes);
          }
          assert.deepEqual([...url.searchParams], [['organization_id', organization]]);
          if (method === 'GET' && pathname === '/api/admin/pos/catalog')
            return route.fulfill({ json: { organization_id: organization, categories: [category], products: [product] } });
          if (method === 'GET' && pathname === '/api/admin/pos/cashier/registers')
            return route.fulfill({ json: { organization_id: organization, total: 0, registers: [] } });
          const headers = request.headers();
          assert.equal(headers['x-lefteria-admin'], '1');
          assert.ok(user.permissions.includes('shop:write'));
          if (method === 'POST') {
            assert.equal(pathname, endpoint + '/media');
            const key = headers['idempotency-key'];
            assert.match(key, /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/);
            const item = uploads.length < 2 ? first : second;
            const body = await new Response(request.postDataBuffer(), { headers }).formData();
            assert.deepEqual([...body.keys()], ['alt', 'file']);
            assert.equal(body.get('alt'), item.alt);
            assert.deepEqual(Buffer.from(await body.get('file').arrayBuffer()), item.bytes);
            if (uploads.length === 1) assert.equal(key, uploads[0], 'Only retry reuses the upload key');
            else assert.ok(!uploads.includes(key), 'New selection requires a new upload key');
            uploads.push(key);
            if (next === 'unavailable') return route.fulfill({ status: 503, json: { code: 'unavailable' } });
            if (next === 'denied') {
              user.permissions = ['shop:read'];
              return route.fulfill({ status: 403, json: { code: 'forbidden' } });
            }
            const metadata = { content_type: 'image/png', width: 144, height: 144 };
            const json = { asset_id: item.asset, variant: 'original', url: item.url, ...metadata,
              variants: [{ name: 'original', ...metadata, bytes: item.bytes.length }] };
            if (next === 'invalid') json.url = first.url;
            else staged = item;
            return route.fulfill({ json });
          }
          assert.equal(method, 'PUT');
          assert.equal(pathname, endpoint);
          assert.notEqual(expectedSave, undefined, 'Only an explicit product save may attach or remove an image');
          assert.deepEqual(request.postDataJSON(), { ...details, expected_version: product.version, image_url: expectedSave });
          product.image_url = expectedSave;
          product.version++;
          saves.push(expectedSave);
          expectedSave = undefined;
          staged = null;
          return route.fulfill({ json: product });
        } catch (error) {
          errors.push(error.message);
          return route.fulfill({ status: 500, json: { code: 'unexpected_fixture_request' } });
        }
      });

      const edit = page.getByRole('button', { name: 'Επεξεργασία · ' + product.name, exact: true });
      const form = page.getByTestId('admin-pos-product-form');
      const picker = form.getByTestId('image-file-picker');
      const preview = form.getByAltText('Ιδιωτική προεπισκόπηση προϊόντος');
      const link = form.getByPlaceholder('https://');
      const button = name => form.getByRole('button', { name, exact: true });
      const save = button('Αποθήκευση προϊόντος');
      const upload = async (item, response) => {
        next = response;
        const count = uploads.length;
        await form.getByPlaceholder('Περιγράψτε το προϊόν').fill(item.alt);
        await picker.locator('input[type=file]').setInputFiles({ name: 'shirt.png', mimeType: 'image/png', buffer: item.bytes });
        await picker.locator('img[src^="blob:"]').waitFor();
        assert.equal(uploads.length, count);
        await button('Μεταφόρτωση εικόνας').click();
      };
      const checkPreview = async (item, stage) => {
        await form.locator('img[src="' + item.url + '"]').waitFor();
        await preview.evaluate(image => image.decode());
        assert.equal(await link.inputValue(), item.url);
        assert.deepEqual(await preview.evaluate(el => [el.naturalWidth, el.naturalHeight, getComputedStyle(el).objectFit]),
          [144, 144, 'contain']);
        await page.evaluate(() => document.fonts.ready);
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 2),
          'POS product editor overflows ' + viewport);
        if (stage && artifacts) {
          await preview.evaluate(image => image.scrollIntoView({ block: 'center', behavior: 'instant' }));
          const name = 'pos-media-' + stage + '-' + viewport + '.png';
          await page.screenshot({ path: path.join(artifacts, name), animations: 'disabled' });
          screenshots.push(name);
        }
      };
      const saveAndReopen = async url => {
        expectedSave = url;
        await save.click();
        await form.waitFor({ state: 'detached' });
        await edit.waitFor();
        assert.equal(expectedSave, undefined);
        await page.reload({ waitUntil: 'domcontentloaded' });
        await edit.click();
        assert.equal(await link.inputValue(), url ?? '');
      };
      await page.goto(base + '/admin/pos#pos-products-heading', { waitUntil: 'domcontentloaded' });
      await edit.click();
      assert.equal(await picker.locator('input[type=file]').isDisabled(), true);
      await upload(first, 'unavailable');
      const retry = button('Δοκιμή ξανά');
      await retry.waitFor();
      assert.equal(await save.isDisabled(), true);
      assert.equal(await picker.count(), 0);
      assert.equal(await link.isDisabled(), true);
      next = 'ok';
      await retry.click();
      await checkPreview(first, 'staged');
      assert.equal(await picker.count(), 0);
      assert.equal(product.image_url, null);
      await saveAndReopen(first.url);
      await checkPreview(first, 'saved');

      await upload(second, 'invalid');
      await retry.waitFor();
      assert.equal(await save.isDisabled(), true);
      await button('Ακύρωση μεταφόρτωσης').click();
      await checkPreview(first);
      await upload(second, 'ok');
      await checkPreview(second);
      await button('Απόρριψη νέας εικόνας').click();
      await checkPreview(first);
      assert.equal(product.image_url, first.url);
      await upload(second, 'ok');
      await checkPreview(second);
      await saveAndReopen(second.url);
      await checkPreview(second);
      await button('Αφαίρεση εικόνας').click();
      assert.equal(await preview.count(), 0);
      assert.equal(product.image_url, second.url);
      await saveAndReopen(null);
      assert.equal(await preview.count(), 0);
      await upload(second, 'denied');
      await form.waitFor({ state: 'detached' });
      await page.getByTestId('admin-pos-products').waitFor();
      assert.equal(await edit.count(), 0);
      assert.equal(await picker.count(), 0);
      assert.deepEqual(saves, [first.url, second.url, null]);
      assert.equal(uploads.length, 6);
      assert.deepEqual(errors, []);
      results.push({ viewport, role: user.role, uploads: uploads.length, saves: saves.length, screenshots });
    } catch (error) {
      throw new Error('POS product media (' + viewport + ') ' + errors.join(', '), { cause: error });
    } finally { await context.close(); }
  }
  return results;
}
