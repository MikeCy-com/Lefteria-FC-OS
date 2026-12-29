// In these two fixtures, a layout shift can hover a home link just as the test
// reloads the editor. Defer that unrelated preload until the link is pressed.
// Real requests (including failed requests) still reach the fixture assertions.
export async function isolateMediaEditorReload(page) {
  await page.addInitScript(() => {
    document.addEventListener('mouseover', event => {
      if (!(event.target instanceof Element)) return;
      event.target.closest('a[href="/admin"]')?.setAttribute('data-sveltekit-preload-data', 'tap');
    }, { capture: true });
  });
}
