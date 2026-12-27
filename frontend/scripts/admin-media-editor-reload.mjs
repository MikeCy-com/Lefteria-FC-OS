// A layout shift can put the admin link under the pointer. Track the whole
// SvelteKit hover preload, including imports started by earlier responses.
export function mediaEditorReload(page) {
  const pending = new Set();
  page.on('request', request => pending.add(request));
  page.on('requestfinished', request => pending.delete(request));
  page.on('requestfailed', request => pending.delete(request));
  return async () => {
    await page.mouse.move(-1, -1);
    const deadline = Date.now() + 30_000;
    do {
      await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
      if (Date.now() > deadline) throw new Error('Pending requests before media reload: ' +
        [...pending].map(request => new URL(request.url()).pathname).join(', '));
    } while (pending.size);
    await page.reload({ waitUntil: 'domcontentloaded' });
  };
}
