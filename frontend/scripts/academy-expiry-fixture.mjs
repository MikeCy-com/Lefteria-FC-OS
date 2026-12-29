import assert from 'node:assert/strict';

// Exercise the real focus refresh in the loopback browser fixtures. Keep the
// lesson request pending until the same document has cleared the learner.
export async function expireWhilePending(page, pending, release) {
  const origin=new URL(page.url());
  assert.equal(origin.protocol,'http:');
  assert.equal(origin.hostname,'127.0.0.1');
  assert.equal(new URL(pending.url()).origin,origin.origin);
  const summary=origin.origin+'/api/mobile/app/notifications/unread-summary';
  const switches=[];
  const onRequest=request=>{
    if(new URL(request.url()).pathname==='/api/mobile/auth/switch-role')switches.push(request.method());
  };
  const settled=Promise.withResolvers();
  const onSettled=request=>{if(request===pending)settled.resolve();};
  page.on('request',onRequest);
  page.on('requestfinished',onSettled);
  page.on('requestfailed',onSettled);
  try{
    await page.route(summary,route=>route.fulfill({
      status:401,headers:{'Cache-Control':'private, no-store'},json:{}
    }),{times:1});
    const response=page.waitForResponse(reply=>reply.url()===summary&&reply.status()===401);
    await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
    assert.equal((await response).request().method(),'GET');
    await page.getByTestId('mobile-app').waitFor({state:'detached'});
    await page.waitForFunction(()=>localStorage.getItem('mobile_token')===null&&
      localStorage.getItem('mobile_available_roles')===null);
    release();
    // An abort is also a valid outcome when the protected view unmounts.
    let timer;
    try{
      await Promise.race([settled.promise,new Promise((_,reject)=>{
        timer=setTimeout(()=>reject(new Error('Pending learner request did not settle')),12_000);
      })]);
    }finally{clearTimeout(timer);}
    await page.evaluate(()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done()))));
    assert.deepEqual(switches,[]);
    assert.equal(await page.getByTestId('mobile-app').count(),0);
    assert.equal(await page.evaluate(()=>localStorage.getItem('mobile_token')),null);
  }finally{
    release();
    page.off('request',onRequest);
    page.off('requestfinished',onSettled);
    page.off('requestfailed',onSettled);
  }
}
