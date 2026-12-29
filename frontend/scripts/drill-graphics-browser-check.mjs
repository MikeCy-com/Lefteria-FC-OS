import assert from 'node:assert/strict';
import {verifyFootballGraphicsFramebuffers} from './football-graphics-framebuffer-check.mjs';
import path from 'node:path';
import {writeFile} from 'node:fs/promises';
import {PerspectiveCamera,Vector3} from 'three';
import {drillCameraPose,drillPointToWorld} from '../src/lib/admin/drill-scene-input.ts';

/** Test-only observation of the unmodified native texture painter. */
export function observeFootballClubBrand(){
  const raster=new Map(),api=CanvasRenderingContext2D.prototype;
  const nativeGetContext=HTMLCanvasElement.prototype.getContext;
  HTMLCanvasElement.prototype.getContext=function(type,options,...args){
    // Screenshots are taken after a submitted draw; preserve only the test
    // display buffer, without changing production context or texture policy.
    if(type==='webgl2'&&['football-iq-canvas','drill-3d-canvas'].includes(this.dataset.testid))
      return nativeGetContext.call(this,type,{...options,preserveDrawingBuffer:true},...args);
    return nativeGetContext.call(this,type,options,...args);
  };
  for(const method of ['fillText','strokeText']){
    const native=api[method];
    api[method]=function(text,x,y,maxWidth){
      const canvas=this.canvas;
      const board=canvas.width===1536&&canvas.height===192&&x===824&&y===93;
      const kit=canvas.width===1024&&canvas.height===512&&
        ((x===256&&(y===205||y===304))||(x===768&&(y===106||y===275)));
      const result=native.apply(this,arguments);
      if(board||kit){
        const m=this.measureText(text),scale=Math.min(1,maxWidth/m.width);
        const row=raster.get(canvas)??{kind:board?'board':'kit',width:canvas.width,height:canvas.height,calls:[]};
        const pad=method==='strokeText'?this.lineWidth/2:0;
        row.calls.push({method,text,x,y,maxWidth,rawWidth:m.width,ink:method==='strokeText'?this.strokeStyle:this.fillStyle,
          left:x-m.actualBoundingBoxLeft*scale-pad,right:x+m.actualBoundingBoxRight*scale+pad,
          top:y-m.actualBoundingBoxAscent-pad,bottom:y+m.actualBoundingBoxDescent+pad});
        raster.set(canvas,row);
      }
      return result;
    };
  }
  window.__footballClubBrand=()=>[...raster.values()];
  window.__footballClubBrandPng=(kind,text)=>{
    const image=[...raster].find(([,row])=>row.kind===kind&&row.calls.some(call=>call.text===text));
    return image?.[0].toDataURL('image/png')??null;
  };
}

export async function assertFootballClubBrand(page,{allKits=false}={}){
  const textures=await page.evaluate(()=>window.__footballClubBrand());
  const boardMaps=textures.filter(row=>row.kind==='board'),boards=boardMaps.flatMap(row=>row.calls);
  const labels=['ΛΕΥΤΕΡΙΑ FC','ΣΧΟΛΗ ΠΟΔΟΣΦΑΙΡΟΥ','ΜΑΘΑΙΝΟΥΜΕ ΜΑΖΙ'];
  assert.equal(boardMaps.length,3,'Opposite sides share only three neutral display maps');
  assert.deepEqual(boards.map(c=>c.text).sort(),labels.sort());
  assert.ok(boards.every(c=>c.method==='fillText'),'The neutral graphics must paint native text');
  const kits=textures.filter(row=>row.kind==='kit');
  assert.ok(kits.length);
  const styles=new Set();
  for(const kit of kits){
    const number=kit.calls.find(c=>c.method==='fillText'&&c.x===256&&c.y===304);
    assert.ok(number&&/^[1-9][0-9]*$/.test(number.text),'Fronts carry a player number');
    assert.ok(kit.calls.some(c=>c.method==='fillText'&&c.text==='ΛΕΥΤΕΡΙΑ'&&c.x===256&&c.y===205));
    const outline=kit.calls.find(c=>c.method==='strokeText'&&c.x===768&&c.y===275);
    assert.ok(outline&&outline.text===number.text,'Match the outlined back number to the chest');
    assert.ok(kit.calls.some(c=>c.method==='fillText'&&c.x===768&&c.y===275&&c.text===number.text));
    const style=new Map([['#ffde79','home'],['#521b2d','away'],['#083b41','keeper']]).get(outline.ink);
    assert.ok(style,'Recognized shirt ink for each atlas');
    styles.add(style);
    assert.ok(kit.calls.some(c=>c.method==='fillText'&&c.text===(style==='away'?'ACADEMY':'ΛΕΥΤΕΡΙΑ FC')&&c.x===768&&c.y===106));
  }
  assert.ok(styles.has('home'),'Home kit retains its separate branded back');
  if(allKits)assert.deepEqual([...styles].sort(),['away','home','keeper'],
    'All three distinct kit designs are rendered');
  for(const row of textures)for(const call of row.calls){
    assert.doesNotMatch(call.text,/LEFTERIA/i);
    assert.ok(call.rawWidth>0&&call.right>call.left&&call.bottom>call.top,'The real font reports positive ink bounds');
    assert.ok(call.left>=(row.kind==='board'?164:0)&&call.right<=row.width&&
      call.top>=0&&call.bottom<=(row.kind==='board'?176:row.height),
      'The ink fits the actual texture clear of the board crest and stripe: '+JSON.stringify(call));
  }
  return {boards:[...new Set(boards.map(c=>c.text))],jerseyAtlases:kits.length};
}

/** Loopback only: inspect the real shared Mesh resources at supported scales,
 * independently of screenshot pixels and without shipping a debug endpoint. */
export async function assertStadiumLedGeometry(page,width,height,sightlines=[]){
  const result=await page.evaluate(async({width,height,sightlines})=>{
    const [{createFootballEnvironment},{createFootballResources},THREE]=await Promise.all([
      import('/src/lib/football/environment.ts'),import('/src/lib/football/resources.ts'),import('/node_modules/.vite/deps/three.js')
    ]);
    const scene=new THREE.Scene();
    const resources=createFootballResources({capabilities:{getMaxAnisotropy:()=>1}});
    try{
      const protectRoofView=createFootballEnvironment(scene,resources,{width,height});scene.updateMatrixWorld(true);
      const roofs=scene.children.filter(child=>child.name.startsWith('Stadium roof '));
      const eaves=scene.getObjectByName('Stadium eaves');
      const roofViews=sightlines.map(({from})=>{
        protectRoofView(new THREE.Vector3(...from));return [roofs.filter(child=>child.visible).length,eaves.count];
      });
      const boards=scene.children.filter(child=>child.name.startsWith('Stadium LED '));
      const rows=boards.map(board=>({name:board.name,x:board.position.x,z:board.position.z,
        width:board.geometry.parameters.width,height:board.geometry.parameters.height,
        top:board.position.y+board.geometry.parameters.height/2,shadows:board.castShadow||board.receiveShadow}));
      const blocked=sightlines.map(({from,to})=>{
        const origin=new THREE.Vector3(...from),delta=new THREE.Vector3(...to).sub(origin);
        return new THREE.Raycaster(origin,delta.clone().normalize(),0,delta.length()).intersectObjects(boards,false).length;
      });
      return {rows,blocked,roofViews,roofs:roofs.length,maps:new Set(boards.map(board=>board.material.map)).size,
        upperDeck:scene.children.filter(child=>child.name.startsWith('Stadium upper deck ')).length};
    }finally{resources.dispose();}
  },{width,height,sightlines});
  assert.equal(result.rows.length,6,'There are no extra panel draw submissions');
  assert.equal(result.maps,3);
  assert.ok(result.rows.every(row=>row.top<=.895&&row.height>.8&&!row.shadows));
  const w=width/100,d=height/100;
  for(const sign of [-1,1]){
    const side=result.rows.filter(row=>row.name==='Stadium LED touchline'&&Math.sign(row.z)===sign).sort((a,b)=>a.x-b.x);
    assert.equal(side.length,2);
    assert.ok(side.every(row=>Math.abs(row.z)===d/2+2.02&&Math.abs(row.x)+row.width/2<w/2));
    assert.ok((side[0].width+side[1].width)/w>=.70);
    assert.ok(side[1].x-side[1].width/2-(side[0].x+side[0].width/2)>.35);
    const ends=result.rows.filter(row=>row.name==='Stadium LED goal line'&&Math.sign(row.x)===sign);
    assert.equal(ends.length,1);const [end]=ends;
    assert.equal(Math.abs(end.x),w/2+2.52);
    assert.ok(end.width/d>=.70&&end.width<d);
  }
  assert.deepEqual(result.blocked,sightlines.map(()=>0),'LEDs do not occlude tested camera-to-play sightlines');
  assert.equal(result.roofs,8);
  assert.equal(result.upperDeck,0,'The shared default used by Drill stays on the original lightweight stadium');
  if(width===3000&&height===2000)assert.deepEqual(result.roofViews,sightlines.map(()=>[8,8]),
    'Ordinary full-field coach view keeps every overhead pair');
  return result.rows;
}

/** Native GPU observations. Nothing is exposed by, or added to, production UI. */
function observeGraphics(){
  const original=HTMLCanvasElement.prototype.getContext,seen=new WeakSet(),records=[];
  HTMLCanvasElement.prototype.getContext=function(type,...args){
    const gl=original.call(this,type,...args);
    if(!gl||!['webgl','webgl2'].includes(type)||seen.has(gl))return gl;
    seen.add(gl);
    const record={canvas:this,gl,draws:0,triangles:0,buffers:new Set(),textures:new Set(),programs:new Set()};records.push(record);
    for(const [create,remove,set] of [['createBuffer','deleteBuffer','buffers'],['createTexture','deleteTexture','textures'],['createProgram','deleteProgram','programs']]){
      const make=gl[create].bind(gl),drop=gl[remove].bind(gl);
      gl[create]=(...values)=>{const value=make(...values);if(value)record[set].add(value);return value;};
      gl[remove]=value=>{record[set].delete(value);return drop(value);};
    }
    for(const name of ['drawArrays','drawElements','drawArraysInstanced','drawElementsInstanced']){
      const draw=gl[name]?.bind(gl);if(!draw)continue;
      gl[name]=(...values)=>{
        record.draws++;
        if(values[0]===gl.TRIANGLES){const count=name.startsWith('drawArrays')?values[2]:values[1];record.triangles+=count/3*(name.endsWith('Instanced')?values.at(-1):1);}
        return draw(...values);
      };
    }
    return gl;
  };
  window.__drillGraphicsStats=()=>records.filter(row=>row.canvas.getAttribute('data-testid')==='drill-3d-canvas').map(row=>({
    connected:row.canvas.isConnected,lost:row.gl.isContextLost(),draws:row.draws,triangles:row.triangles,
    buffers:row.buffers.size,textures:row.textures.size,programs:row.programs.size
  }));
}

/** Existing actual /admin/drills route, isolated synthetic API identities. */
export async function verifyDrillGraphics(browser,base,artifacts){
  const results=[],id='11111111-1111-4111-8111-111111111151',organization='lefteria_fc_academy';
  const kinds=['player','opponent','keeper','ball','cone','mannequin','goal'];
  const initialPositions=[{x:20,y:25},{x:65,y:30},{x:88,y:50},{x:26,y:25},{x:40,y:25},{x:58,y:70},{x:90,y:70}];
  for(const viewport of [{name:'desktop',width:1440,height:1000,touch:false},{name:'phone',width:390,height:844,touch:true}]){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},hasTouch:viewport.touch,
      isMobile:viewport.touch,deviceScaleFactor:1,locale:'el-GR',reducedMotion:'no-preference'});
    let releaseSave;
    try{
      await context.addInitScript(observeGraphics);
      await context.addInitScript(observeFootballClubBrand);
      const page=await context.newPage();page.setDefaultTimeout(30000);
      const errors=[],warnings=[],unexpected=[],writes=[],cases=[];
      let saved=null,holdSave=false,role='super_admin';
      page.on('pageerror',error=>errors.push(error.message));
      page.on('console',message=>{
        if(message.type()==='error'&&!message.location().url.includes('/auth/profile/photo'))errors.push(message.text());
        if(message.type()==='warning')warnings.push(message.text());
      });
      await page.route('**/api/admin/**',async route=>{
        const request=route.request(),url=new URL(request.url()),pathname=url.pathname.replace(/\/$/,'');
        const send=(status,json)=>route.fulfill({status,json});
        if(pathname==='/api/admin/auth/me')return send(200,{user:{id,username:'synthetic-drill-coach',name:'Δοκιμαστικός Προπονητής',role,
          permissions:role==='super_admin'?['*:*']:['training:read'],organizations:[{id:organization,name:'Lefteria FC Academy'}]},expires_at:'2090-01-01T00:00:00Z'});
        if(pathname==='/api/admin/auth/profile/photo')return send(404,{code:'synthetic_no_profile_photo'});
        if(pathname==='/api/admin/academy/drills'&&request.method()==='GET'){
          const status=url.searchParams.get('status');
          return send(200,{organization_id:organization,drills:saved&&(status==='all'||status===saved.status)?[saved]:[],next_offset:null});
        }
        if((pathname==='/api/admin/academy/drills'&&request.method()==='POST')||(pathname===`/api/admin/academy/drills/${id}`&&request.method()==='PUT')){
          const body=request.postDataJSON();writes.push(structuredClone(body));
          assert.equal(role,'super_admin');assert.equal(request.headers()['x-lefteria-admin'],'1');
          assert.equal(body.expected_version,saved?.version??0);
          if(holdSave)await new Promise(resolve=>{releaseSave=resolve;});
          saved={id,organization_id:organization,title:body.title,category:body.category,age_band:body.age_band,duration_minutes:body.duration_minutes,
            objective:body.objective,instructions:body.instructions,status:'draft',version:body.expected_version+1,coaching_content:JSON.parse(body.coaching_content_json)};
          return send(request.method()==='POST'?201:200,saved);
        }
        const images=/^\/api\/admin\/academy\/drills\/([^/]+)\/versions\/(\d+)\/images$/.exec(pathname);
        if(images)return send(200,{drill_id:images[1],drill_version:Number(images[2]),images:[],next_offset:null});
        unexpected.push(request.method()+' '+pathname);return send(503,{code:'unexpected_fixture_request'});
      });
      const editor=()=>page.getByTestId('drill-animation-editor');
      const ready=async()=>{
        await editor().locator('[data-testid="drill-perspective-pitch"][data-renderer="ready"]').waitFor();
        await page.evaluate(()=>document.fonts.ready);await page.waitForTimeout(120);
      };
      const coords=async()=>({x:Number(await editor().getByLabel('X',{exact:true}).inputValue()),y:Number(await editor().getByLabel('Y',{exact:true}).inputValue())});
      const setCoords=async point=>{await editor().getByLabel('X',{exact:true}).fill(String(point.x));await editor().getByLabel('Y',{exact:true}).fill(String(point.y));};
      const select=async index=>editor().locator('.object-selection button').nth(index).click();
      const stats=async()=>page.evaluate(()=>window.__drillGraphicsStats());
      const currentStats=async()=>{const active=(await stats()).filter(row=>row.connected);assert.equal(active.length,1);return active[0];};
      const idle=async()=>{
        await editor().getByTestId('drill-3d-canvas').scrollIntoViewIfNeeded();
        let prior=await currentStats(),stable=0;
        for(let attempt=0;attempt<12;attempt++){
          await page.waitForTimeout(250);const current=await currentStats();
          stable=current.draws===prior.draws?stable+1:0;prior=current;
          if(stable>=2){await page.waitForTimeout(500);const final=await currentStats();assert.equal(final.draws,current.draws,'settled diagram must stop drawing');return final;}
        }
        assert.fail('diagram did not settle into a zero-draw state');
      };
      const fit=async()=>{await editor().getByRole('button',{name:'Όλο το γήπεδο',exact:true}).click();await ready();};
      const screen=async(point,height=0)=>{
        const canvas=editor().getByTestId('drill-3d-canvas');await canvas.scrollIntoViewIfNeeded();
        const rect=await canvas.boundingBox();assert.ok(rect);
        const current=await coords(),focused=await editor().getByRole('button',{name:'Επιλεγμένο αντικείμενο',exact:true}).getAttribute('aria-pressed')==='true';
        const view=await editor().getByTestId('drill-perspective-pitch').getAttribute('data-camera');
        const pose=drillCameraPose(view,current,rect.width/rect.height,focused,1),camera=new PerspectiveCamera(pose.fov,rect.width/rect.height,.08,600);
        camera.position.set(pose.position.x,pose.position.y,pose.position.z);camera.lookAt(pose.target.x,pose.target.y,pose.target.z);camera.updateMatrixWorld();
        const world=drillPointToWorld(point),projected=new Vector3(world.x,height,world.z).project(camera);
        return {x:rect.x+(projected.x+1)*rect.width/2,y:rect.y+(1-projected.y)*rect.height/2};
      };
      const tap=async point=>{if(viewport.touch)await page.touchscreen.tap(point.x,point.y);else await page.mouse.click(point.x,point.y);};
      const drag=async(from,to,cancel=false)=>{
        if(viewport.touch){
          const session=await context.newCDPSession(page);
          try{
            const point=(x,y)=>[{x,y,radiusX:4,radiusY:4,force:1}];
            await session.send('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:point(from.x,from.y)});
            for(let step=1;step<=5;step++){await session.send('Input.dispatchTouchEvent',{type:'touchMove',touchPoints:point(from.x+(to.x-from.x)*step/5,from.y+(to.y-from.y)*step/5)});await page.waitForTimeout(25);}
            await session.send('Input.dispatchTouchEvent',{type:cancel?'touchCancel':'touchEnd',touchPoints:[]});
          }finally{await session.detach();}
        }else{
          await page.mouse.move(from.x,from.y);await page.mouse.down();await page.mouse.move(to.x,to.y,{steps:5});
          if(cancel)await editor().getByTestId('drill-3d-canvas').dispatchEvent('pointercancel',{pointerId:1,isPrimary:true});
          await page.mouse.up();
        }
        await page.waitForTimeout(80);
      };
      const capture=async name=>{
        await editor().getByTestId('drill-3d-surface').scrollIntoViewIfNeeded();
        if(artifacts)await editor().screenshot({path:path.join(artifacts,`drill-graphics-${name}-${viewport.name}.png`),animations:'disabled'});
      };

      try{
      await page.goto(base+'/admin/drills',{waitUntil:'domcontentloaded'});
      const library=page.getByTestId('central-academy-drills');
      const emptyCatalogue=library.getByRole('status').getByRole('heading',{name:'Δεν υπάρχουν εγκεκριμένες ασκήσεις.',exact:true});
      await emptyCatalogue.waitFor();
      // A filtered search has a distinct empty state and a route back to the catalogue.
      const search=library.getByRole('searchbox',{name:'Αναζήτηση',exact:true});
      await search.fill('Πάσα');
      await library.getByRole('button',{name:'Αναζήτηση',exact:true}).click();
      await library.getByRole('status').getByRole('heading',{name:'Δεν βρέθηκαν ασκήσεις.',exact:true}).waitFor();
      await library.getByRole('button',{name:'Προβολή όλων των εγκεκριμένων',exact:true}).click();
      await emptyCatalogue.waitFor();
      assert.equal(await search.inputValue(),'');
      assert.equal(await page.getByTestId('drill-3d-canvas').count(),0,'catalogue must not initialize a graphics scene');
      await page.getByTestId('admin-new-drill').click();
      await page.getByLabel('Τίτλος',{exact:true}).fill('Πάσα και κίνηση στον χώρο');
      await page.getByLabel('Στόχος',{exact:true}).fill('Συνεργασία, σωστή τοποθέτηση και πρώτη επαφή.');
      await page.getByLabel('Οδηγίες',{exact:true}).fill('Μετακινήσου μετά την πάσα και πρόσφερε επιλογή στον συμπαίκτη.');
      await page.getByRole('button',{name:'Διάγραμμα & κίνηση',exact:true}).click();
      await editor().getByRole('button',{name:'+ Δημιουργία διαγράμματος',exact:true}).click();await ready();
      assert.equal(await editor().getByRole('button',{name:'3D · Διαγώνια',exact:true}).getAttribute('aria-pressed'),'true');
      assert.equal(await editor().getByRole('button',{name:'Επιλεγμένο αντικείμενο',exact:true}).getAttribute('aria-pressed'),'true');
      await capture('shared-player');cases.push('Default shared 3D player and focus');
      const quality=editor().getByTestId('drill-3d-graphics-quality');
      assert.equal(await quality.inputValue(),'auto','The safe default is unchanged');
      const originalCanvas=await editor().getByTestId('drill-3d-canvas').elementHandle();
      const positionBeforeQuality=await coords();
      await verifyFootballGraphicsFramebuffers(page,viewport,originalCanvas,quality,async preset=>{
        assert.equal(await quality.inputValue(),preset);
        assert.ok(await originalCanvas.evaluate(canvas=>canvas.isConnected),'Graphics adjustments keep the same drill scene');
        assert.equal(await editor().getByTestId('drill-perspective-pitch').getAttribute('data-renderer'),'ready');
        assert.deepEqual(await coords(),positionBeforeQuality,'Resolution cannot alter a saved position');
      });
      // Quality-switch assertions are part of the existing default shared-scene acceptance group.
      await fit();
      await tap(await screen({x:30,y:30}));assert.deepEqual(await coords(),{x:30,y:30});
      const from=await screen({x:30,y:30},.9),to={x:from.x+40,y:from.y+18};
      await drag(from,to);const moved=await coords();assert.notDeepEqual(moved,{x:30,y:30});
      const cancelFrom=await screen(moved,.9);await drag(cancelFrom,{x:cancelFrom.x+25,y:cancelFrom.y+20},true);
      assert.deepEqual(await coords(),moved,'pointercancel must discard the uncommitted drag preview');
      await setCoords({x:30,y:30});
      await editor().getByTestId('drill-3d-surface').focus();await page.keyboard.press('ArrowRight');await page.keyboard.press('Shift+ArrowDown');
      assert.deepEqual(await coords(),{x:31,y:35});cases.push('Native tap, drag, cancel and keyboard positioning');
      await setCoords(initialPositions[0]);
      for(let index=1;index<kinds.length;index++){
        await editor().getByTestId('animation-object-kind').selectOption(kinds[index]);
        await editor().getByRole('button',{name:'+ Προσθήκη',exact:true}).click();
        assert.notDeepEqual(await coords(),initialPositions[index-1],'new objects must not stack on the last object');
        await setCoords(initialPositions[index]);
      }
      await fit();await select(0);
      await tap(await screen(initialPositions[1],.9));
      assert.equal(await editor().locator('.object-selection button').nth(1).getAttribute('aria-pressed'),'true');
      assert.deepEqual(await coords(),initialPositions[1]);
      await select(2);await editor().getByRole('button',{name:'Επιλεγμένο αντικείμενο',exact:true}).click();await capture('keeper');
      await select(0);await editor().getByRole('button',{name:'Επιλεγμένο αντικείμενο',exact:true}).click();await capture('focus');
      await fit();const clubBrand=await assertFootballClubBrand(page,{allKits:true});
      const fullRect=await editor().getByTestId('drill-3d-canvas').boundingBox();
      const pose=drillCameraPose('diagonal',await coords(),fullRect.width/fullRect.height,false,1);
      await assertStadiumLedGeometry(page,3000,2000,[{from:[pose.position.x,pose.position.y,pose.position.z],to:[0,.12,0]}]);
      await capture('all-kinds');cases.push('All seven kinds, direct player selection, distinct keeper and fit/focus');

      const addNine=async()=>{
        await editor().getByTestId('animation-object-kind').selectOption('player');
        for(let i=0;i<9;i++)await editor().getByRole('button',{name:'+ Προσθήκη',exact:true}).click();
        assert.equal(await editor().locator('.object-selection button').count(),16);
        assert.equal(await editor().getByRole('button',{name:'+ Προσθήκη',exact:true}).isDisabled(),true);await fit();
      };
      const removeNine=async()=>{for(let i=0;i<9;i++)await editor().getByRole('button',{name:'Αφαίρεση αντικειμένου',exact:true}).click();};
      await addNine();const peak=await idle();await capture('sixteen-objects');
      await removeNine();await addNine();const repeated=await idle();
      assert.equal(repeated.buffers,peak.buffers,'repeated object add/remove must reuse geometry buffers');
      assert.equal(repeated.textures,peak.textures,'repeated object add/remove must reuse textures');
      assert.equal(repeated.programs,peak.programs,'repeated object add/remove must reuse shaders');
      await removeNine();cases.push('16 objects, repeated pool reuse and settled idle');

      await select(0);await editor().getByLabel('Διάρκεια βήματος',{exact:true}).selectOption('10');
      await editor().getByRole('button',{name:'+ Βήμα',exact:true}).click();await setCoords({x:45,y:40});
      await select(3);await setCoords({x:50,y:42});
      const nextPositions=initialPositions.map(point=>({...point}));nextPositions[0]={x:45,y:40};nextPositions[3]={x:50,y:42};
      // Phone-class WebGL can take several seconds for the real touch/scroll
      // sequence below. A six-second animation expired before native Pause on
      // slower devices, making the acceptance test timing-dependent. Use the
      // maximum valid frame duration at half speed (40 seconds total); the
      // test still pauses immediately and verifies the same saved positions.
      const expected={version:1,objects:kinds,frames:[{seconds:10,positions:initialPositions},{seconds:10,positions:nextPositions}]};
      await editor().getByLabel('Ταχύτητα',{exact:true}).selectOption('0.5');
      await editor().getByRole('button',{name:'▶ Αναπαραγωγή',exact:true}).click();await page.waitForTimeout(100);
      assert.equal(await editor().getByLabel('X',{exact:true}).isDisabled(),true);
      const playingCoordinates=await coords();await tap(await screen({x:40,y:20}));
      assert.deepEqual(await coords(),playingCoordinates,'playback input must not edit a saved frame');
      const pauseButton=editor().getByRole('button',{name:'Παύση',exact:true});
      // The canvas action scrolls the toolbar away. Expose Pause through normal
      // scrolling before native activation, keeping it clear of the sticky header.
      await pauseButton.evaluate(button=>button.scrollIntoView({block:'center',inline:'nearest',behavior:'instant'}));
      assert.equal(await pauseButton.isEnabled(),true,'Pause must still be enabled after normal scrolling');
      const pauseProof=await pauseButton.evaluate(button=>{
        const bounds=button.getBoundingClientRect(),centre={x:bounds.left+bounds.width/2,y:bounds.top+bounds.height/2};
        const hit=document.elementFromPoint(centre.x,centre.y);
        return {phase:'before-native-pause',enabled:!button.disabled,bounds:{left:bounds.left,top:bounds.top,right:bounds.right,bottom:bounds.bottom,width:bounds.width,height:bounds.height},
          viewport:{width:innerWidth,height:innerHeight},centre,unobscured:hit===button||button.contains(hit)};
      });
      assert.equal(pauseProof.enabled,true);
      assert.ok(pauseProof.bounds.width>0&&pauseProof.bounds.height>0&&pauseProof.bounds.left>=0&&pauseProof.bounds.top>=0&&
        pauseProof.bounds.right<=pauseProof.viewport.width&&pauseProof.bounds.bottom<=pauseProof.viewport.height,'Pause must be inside the actual viewport');
      assert.equal(pauseProof.unobscured,true,'Pause centre must receive native pointer input');
      assert.equal(await pauseButton.isEnabled(),true,'Pause must remain enabled immediately before native activation');
      await tap(pauseProof.centre);
      const resumeButton=editor().getByRole('button',{name:'▶ Συνέχεια',exact:true});
      await resumeButton.waitFor({state:'visible'});assert.equal(await resumeButton.isEnabled(),true);
      assert.equal(await pauseButton.isDisabled(),true,'Successful Pause must disable its control');
      assert.equal(await editor().getByLabel('X',{exact:true}).isDisabled(),true);
      // Capture evidence after successful native Pause so PNG processing cannot
      // consume the 40-second playback window before activation.
      if(artifacts){
        await page.screenshot({path:path.join(artifacts,`drill-graphics-paused-state-viewport-${viewport.name}.png`),fullPage:false,animations:'disabled'});
        await writeFile(path.join(artifacts,`drill-graphics-pause-before-input-${viewport.name}.json`),JSON.stringify(pauseProof,null,2));
      }
      await editor().getByTestId('drill-3d-canvas').scrollIntoViewIfNeeded();const paused=await idle();
      await editor().getByRole('button',{name:'↺ Αρχή',exact:true}).click();await select(0);
      assert.deepEqual(await coords(),initialPositions[0]);cases.push('Playback, pause and edit guards preserve frames');

      holdSave=true;await page.getByRole('button',{name:'Αποθήκευση πρόχειρου',exact:true}).click();
      await page.waitForFunction(()=>document.querySelector('[aria-label="X"]')?.disabled===true);
      const disabledCoordinates=await coords();await tap(await screen({x:25,y:15}));
      assert.deepEqual(await coords(),disabledCoordinates,'saving must disable 3D edits');
      assert.equal(writes.length,1);assert.deepEqual(JSON.parse(writes[0].coaching_content_json).animation,expected);
      holdSave=false;releaseSave();releaseSave=null;
      await page.getByText('Η νέα έκδοση αποθηκεύτηκε: Πρόχειρο.',{exact:true}).waitFor();
      const card=page.getByTestId('drill-library-card');await card.waitFor();
      assert.deepEqual(saved.coaching_content.animation,expected);
      assert.equal(await page.getByTestId('drill-3d-canvas').count(),0,'saved library thumbnail remains lightweight');
      await card.locator('summary').click();
      assert.equal(await editor().getByLabel('X',{exact:true}).count(),0);
      assert.equal(await page.getByTestId('drill-3d-canvas').count(),0,'readonly preview waits for explicit3D choice');
      await editor().getByRole('button',{name:'3D · Διαγώνια',exact:true}).click();await ready();
      await editor().getByTestId('drill-3d-canvas').click({position:{x:140,y:220}});
      assert.equal(writes.length,1);await card.locator('[data-row-action=edit]').click();
      await page.getByRole('button',{name:'Διάγραμμα & κίνηση',exact:true}).click();await ready();
      for(let i=0;i<kinds.length;i++){await select(i);assert.deepEqual(await coords(),initialPositions[i]);}
      await editor().locator('.timeline[aria-label="Βήματα κίνησης"] button').nth(1).click();
      for(let i=0;i<kinds.length;i++){await select(i);assert.deepEqual(await coords(),nextPositions[i]);}
      cases.push('Exact v1 save/reopen, saving lock and readonly no-write preview');

      await select(0);await setCoords({x:47,y:43});
      await editor().getByTestId('drill-3d-canvas').evaluate(canvas=>canvas.getContext('webgl2').getExtension('WEBGL_lose_context').loseContext());
      await editor().getByText('Η 3D προβολή δεν είναι διαθέσιμη.',{exact:true}).waitFor();
      assert.deepEqual(await coords(),{x:47,y:43});
      await editor().getByRole('button',{name:'Συνέχεια στην κάτοψη 2D',exact:true}).click();
      await setCoords({x:48,y:44});assert.deepEqual(await coords(),{x:48,y:44});
      await editor().getByRole('button',{name:'3D · Πλάγια',exact:true}).click();await ready();
      assert.deepEqual(await coords(),{x:48,y:44});cases.push('Context-loss recovery preserves unsaved draft');

      for(let cycle=0;cycle<2;cycle++){
        await editor().getByRole('button',{name:'2D · Κάτοψη',exact:true}).click();
        await editor().getByRole('button',{name:'3D · Διαγώνια',exact:true}).click();await ready();
      }
      await editor().getByTestId('drill-3d-canvas').scrollIntoViewIfNeeded();const finalIdle=await idle();
      const hiddenDraws=await currentStats();
      await page.evaluate(()=>{Object.defineProperty(document,'visibilityState',{configurable:true,get:()=> 'hidden'});document.dispatchEvent(new Event('visibilitychange'));});
      await page.waitForTimeout(250);assert.equal((await currentStats()).draws,hiddenDraws.draws,'hidden scene must stop drawing');
      await page.evaluate(()=>{delete document.visibilityState;document.dispatchEvent(new Event('visibilitychange'));});
      await editor().getByRole('button',{name:'2D · Κάτοψη',exact:true}).click();await page.waitForTimeout(100);
      for(const row of await stats())assert.ok(!row.connected&&(row.lost||(row.buffers===0&&row.textures===0&&row.programs===0)),'closed scene must release its context/resources');
      cases.push('Camera reopen teardown, paused/hidden/idle bounded draw loops');
      role='manager';saved={...saved,status:'approved'};
      await page.goto(base+'/admin/drills',{waitUntil:'domcontentloaded'});await card.waitFor();
      assert.equal(await page.getByTestId('admin-new-drill').count(),0,'read-only manager must not receive editing controls');
      assert.equal(await card.locator('[data-row-action=edit]').count(),0);
      await card.locator('summary').click();await editor().getByRole('button',{name:'3D · Διαγώνια',exact:true}).click();await ready();
      await editor().getByTestId('drill-3d-canvas').click({position:{x:140,y:220}});
      assert.equal(writes.length,1);assert.deepEqual(saved.coaching_content.animation,expected);
      cases.push('Read-only manager can inspect shared 3D without edit controls or writes');
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'drill editor overflow');
      assert.deepEqual(unexpected,[]);assert.deepEqual(errors,[]);assert.deepEqual(warnings,[]);
      results.push({viewport:viewport.name,status:'passed',cases,clubBrand,peak,repeated,pauseProof,paused,finalIdle,writes:writes.length});
      }catch(error){
        if(artifacts){
          await page.screenshot({path:path.join(artifacts,`drill-graphics-failure-${viewport.name}.png`),fullPage:true}).catch(()=>{});
          await writeFile(path.join(artifacts,`drill-graphics-failure-${viewport.name}.json`),JSON.stringify({error:error.stack,errors,warnings,unexpected,writes,cases},null,2));
        }
        throw error;
      }
    }finally{releaseSave?.();await context.close();}
  }
  return results;
}
