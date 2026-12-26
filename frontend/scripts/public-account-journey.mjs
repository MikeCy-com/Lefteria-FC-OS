import assert from 'node:assert/strict';

// Exercise the real /profile handoff and the same anchors used by direct links.
export async function verifyPublicAccess(page, origin, width) {
  await page.goto(origin+'/profile',{waitUntil:'networkidle'});
  assert.equal(new URL(page.url()).pathname,'/login');
  const panel=page.locator('.club-access-panel');
  assert.equal(await panel.getByTestId('public-member-login').getAttribute('href'),'/app/login');
  assert.equal(await panel.getByTestId('public-fan-register').getAttribute('href'),'/app/login?mode=register');
  assert.equal(await panel.locator('.club-access-guest').getAttribute('href'),'/app');
  await panel.locator('summary').press('Enter');
  assert.ok(await panel.locator('a[href="/contact"]').isVisible());

  const toggle=page.locator('.policy-outline .toggle');
  const index=page.locator('#policy-index');
  const search=page.locator('.policy-outline input');
  async function checkDestination(id) {
    await page.waitForURL(url=>url.hash==='#'+id);
    await page.waitForFunction(target=>document.activeElement?.id===target,id);
    await index.locator('a[href="#'+id+'"][aria-current="location"]').waitFor({state:'attached'});
    const bottom=await toggle.evaluate(el=>el.getBoundingClientRect().bottom);
    assert.ok(await page.locator('#'+id).evaluate(el=>el.getBoundingClientRect().top>=0));
    if(width<850) {
      assert.equal(await toggle.getAttribute('aria-expanded'),'false');
      assert.ok(await page.locator('#'+id).evaluate((el,edge)=>el.getBoundingClientRect().top>=edge-1,bottom));
    }
  }

  await panel.locator('a[href="/terms#terms-section-accounts"]').click();
  await checkDestination('terms-section-accounts');
  await page.locator('.policy-switch a[href="/privacy"]').click();
  await page.getByTestId('privacy-page').waitFor();
  if(width<850)await toggle.press('Enter');
  await search.fill('ΔΙΟΡΘΩΣΗ');
  assert.equal(await index.locator('a').count(),1);
  assert.equal(await page.locator('.policy-section').count(),9);
  assert.equal(new URL(page.url()).search,'');
  await search.press('Enter');
  await checkDestination('privacy-section-rights');
  if(width<850)await toggle.press('Enter');
  await search.fill('no-matching-section');
  assert.equal(await index.locator('a').count(),0);
  await search.press('Escape');
  assert.equal(await search.inputValue(),'');
  assert.equal(await index.locator('a').count(),9);
  if(width<850) {
    await search.press('Escape');
    assert.ok(await toggle.evaluate(el=>el===document.activeElement));
  }
  assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
}
