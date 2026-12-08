import assert from 'node:assert/strict';

// getComputedStyle reports the requested stack even when the Greek subset failed
// to load. Chromium can identify the actual font used to paint each text run.
export async function assertClubTypefaces(page, selectors) {
  await page.evaluate(() => document.fonts.ready);
  const session = await page.context().newCDPSession(page);
  try {
    await session.send('DOM.enable');
    await session.send('CSS.enable');
    const { root } = await session.send('DOM.getDocument');
    for (const [selector, postScriptFamily] of Object.entries(selectors)) {
      const { nodeId } = await session.send('DOM.querySelector', { nodeId: root.nodeId, selector });
      assert.ok(nodeId, 'Missing text in the font check: ' + selector);
      const { fonts } = await session.send('CSS.getPlatformFontsForNode', { nodeId });
      const rendered = fonts.filter(font => font.glyphCount > 0);
      assert.ok(rendered.length, 'No rendered text at ' + selector);
      for (const font of rendered) {
        assert.ok(font.isCustomFont && font.postScriptName.startsWith(postScriptFamily + '-'),
          selector + ' rendered ' + font.postScriptName + ', expected ' + postScriptFamily);
      }
    }
  } finally {
    await session.detach();
  }
}
