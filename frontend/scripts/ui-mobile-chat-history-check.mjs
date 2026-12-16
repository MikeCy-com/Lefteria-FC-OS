import assert from 'node:assert/strict';

export async function verifyChatHistory(page, origin, bearer) {
  const org='lefteria_fc_academy', group='audit-group';
  const conversation='22222222-2222-4222-8222-222222222222';
  const messages=[
    '/api/mobile/chat/groups/'+org+'/'+group+'/messages',
    '/api/mobile/private/conversations/'+conversation+'/messages'
  ];
  const fixtures=new Map([
    ['/api/mobile/chat/groups',{ready:true,groups:[{organization_id:org,id:group,kind:'academy_group',name:'Ομάδα ελέγχου'}]}],
    ['/api/mobile/private/conversations',{conversations:[{
      id:conversation,organization_id:org,group_id:group,status:'accepted',is_initiator:false,
      partner_id:'33333333-3333-4333-8333-333333333333',partner_role:'parent',partner_name:'Μέλος ελέγχου'
    }]}],
    [messages[0],{channel:'shared',messages:[],next_offset:null}],
    [messages[1],{messages:[],next_offset:null}]
  ]);
  const reads=[];
  await page.route('**/api/mobile/**',async route=>{
    const request=route.request(), url=new URL(request.url()), path=url.pathname;
    if(!fixtures.has(path))return route.fallback();
    assert.equal(request.method(),'GET');
    assert.equal(request.headers().authorization,bearer);
    if(path===messages[0])assert.equal(url.searchParams.get('channel'),'shared');
    reads.push(path);
    return route.fulfill({json:fixtures.get(path)});
  });

  for(const [mode,section,name,param,id] of [
    ['groups','mobile-group-chat','Ομάδα ελέγχου','group',group],
    ['private','mobile-private-chat','Μέλος ελέγχου','conversation',conversation]
  ]){
    const directory=origin+'/app?tab=chat&chat_mode='+mode;
    await page.goto(directory);
    const chat=page.getByTestId(section);
    const row=chat.getByRole('button',{name:new RegExp(name)}).first();
    await row.focus();
    await page.keyboard.press('Enter');
    await page.waitForURL(url=>url.searchParams.get(param)===id);
    const heading=chat.getByRole('heading',{name,exact:true});
    await heading.waitFor();
    assert.equal(await page.getByTestId('bottom-tab-chat').getAttribute('aria-current'),'location');
    if(mode==='groups'){
      assert.equal(new URL(page.url()).searchParams.get('organization_id'),org);
      assert.equal(new URL(page.url()).searchParams.get('channel'),'shared');
    }
    await page.goBack();
    await row.waitFor();
    assert.equal(page.url(),directory);
    await page.goForward();
    await heading.waitFor();
    await page.reload();
    await heading.waitFor();
    const headerBack=page.getByTestId('mobile-header-back');
    await headerBack.waitFor({state:'visible'});
    await headerBack.click();
    await row.waitFor();
    assert.equal(page.url(),directory);
    await headerBack.waitFor({state:'detached'});
    await row.click();
    await page.waitForURL(url=>url.searchParams.get(param)===id);
    await heading.waitFor();
    const recordUrl=page.url();
    await chat.getByRole('button',{name: mode==='groups'?'Ομάδες':'Συνομιλίες',exact:true}).click();
    await row.waitFor();
    assert.equal(page.url(),directory);
    // Cold direct links must return to the correct directory without relying on history.
    await page.goto(recordUrl);
    await heading.waitFor();
    await headerBack.waitFor({state:'visible'});
    await headerBack.click();
    await page.waitForURL(url=>url.pathname==='/app'&&url.searchParams.get('tab')==='chat'&&
      url.searchParams.get('chat_mode')===mode&&
      (mode!=='groups'||url.searchParams.get('channel')==='shared')&&
      !url.searchParams.has(param));
    await row.waitFor();
    await page.reload();
    await row.waitFor();
    assert.equal(await heading.count(),0);
    assert.equal(await page.getByTestId('bottom-tab-chat').getAttribute('aria-current'),'page');
  }
  for(const path of messages)assert.ok(reads.includes(path));
}
