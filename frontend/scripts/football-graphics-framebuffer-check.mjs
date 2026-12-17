import assert from 'node:assert/strict';

/** Verify the real WebGL drawing buffer, not only the selected preset.
 * Keep the existing viewport and restore its DPR after this bounded Chromium
 * emulation. This is a browser resolution check, not physical-device FPS.
 */
export async function verifyFootballGraphicsFramebuffers(page,viewport,canvas,quality,afterSwitch){
  const originalDpr=await page.evaluate(()=>window.devicePixelRatio);
  const session=await page.context().newCDPSession(page);
  const metrics={width:viewport.width,height:viewport.height,mobile:viewport.touch};
  const measurements=[];
  async function selectAndMeasure(preset,dpr){
    await quality.selectOption(preset);
    await afterSwitch(preset);
    const size=await canvas.evaluate(element=>{
      const rect=element.getBoundingClientRect(),gl=element.getContext('webgl2');
      return {cssWidth:rect.width,cssHeight:rect.height,dpr:window.devicePixelRatio,
        width:element.width,height:element.height,
        bufferWidth:gl?.drawingBufferWidth,bufferHeight:gl?.drawingBufferHeight,
        contextLost:!gl||gl.isContextLost()};
    });
    assert.equal(size.dpr,dpr,'Chromium reports the requested device pixel ratio');
    assert.ok(size.cssWidth>0&&size.cssHeight>0,'The active canvas has a layout');
    assert.equal(size.contextLost,false,'The existing WebGL context stays usable');
    const [cap,budget]=preset==='high'?[3,4500000]:preset==='economy'?[1.25,700000]:[2,1600000];
    const expected=Math.min(dpr,cap,Math.sqrt(budget/(size.cssWidth*size.cssHeight)));
    // Three.js floors the physical canvas size after the CSS dimensions have
    // been rounded. Allow one pixel for subpixel layout/browser rounding.
    assert.ok(Math.abs(size.width-Math.floor(Math.round(size.cssWidth)*expected))<=1,
      preset+' must resize the physical canvas width');
    assert.ok(Math.abs(size.height-Math.floor(Math.round(size.cssHeight)*expected))<=1,
      preset+' must resize the physical canvas height');
    assert.equal(size.bufferWidth,size.width,'WebGL renders the requested physical width');
    assert.equal(size.bufferHeight,size.height,'WebGL renders the requested physical height');
    return {...size,preset};
  }
  try{
    await session.send('Emulation.setDeviceMetricsOverride',{...metrics,deviceScaleFactor:3});
    for(const preset of ['high','economy','auto'])measurements.push(await selectAndMeasure(preset,3));
    const pixels=size=>size.bufferWidth*size.bufferHeight;
    assert.ok(pixels(measurements[0])>pixels(measurements[2]),'HD must render more pixels than Auto on a high-DPR viewport');
    assert.ok(pixels(measurements[2])>pixels(measurements[1]),'Eco must render fewer pixels than Auto on a high-DPR viewport');
  }finally{
    try{await session.send('Emulation.setDeviceMetricsOverride',{...metrics,deviceScaleFactor:originalDpr});}
    finally{await session.detach();}
  }
  // Force a new preset transition so the renderer reapplies the restored
  // device ratio even if the CSS box itself did not resize.
  await selectAndMeasure('economy',originalDpr);
  const restored=await selectAndMeasure('auto',originalDpr);
  console.log('Football framebuffer evidence',JSON.stringify({surface:await canvas.getAttribute('data-testid'),
    viewport:viewport.name,measurements,restored}));
}
