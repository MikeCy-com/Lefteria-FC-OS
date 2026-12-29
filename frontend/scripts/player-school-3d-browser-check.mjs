/**
 * Actual /app school/controller, isolated API fixtures and genuine browser input.
 * This helper is called by the existing authenticated audit; it is not a second
 * app or a replacement for backend/credential acceptance. No product hooks are
 * used: Three's public projection math only locates real canvas pointer targets.
 */
import assert from 'node:assert/strict';
import {assertFootballClubBrand,assertStadiumLedGeometry,observeFootballClubBrand} from './drill-graphics-browser-check.mjs';
import {verifyFootballGraphicsFramebuffers} from './football-graphics-framebuffer-check.mjs';
import {mkdir,writeFile} from 'node:fs/promises';
import path from 'node:path';
import {PerspectiveCamera,Vector3} from 'three';
import {nextFootballMotion} from '../src/lib/football/motion.ts';
import {replayPassing} from '../src/lib/mobile/football-iq-engine.ts';
import {footballCameraPose,scenarioToWorld} from '../src/lib/mobile/football-iq-input.ts';
import {achievementDefinitions} from '../src/lib/mobile/matchday.ts';

const now=new Date('2026-12-16T08:30:00Z');
const uuid=n=>'33333333-3333-4333-8333-'+String(n).padStart(12,'0');
const definition={rule_version:1,width:2400,height:1600,tick_limit:10,move_speed:50,
  pressure_speed:10,ball_speed:400,contact_radius:40,initial_carrier:1,
  actors:[{id:1,attacker:true,start:{x:450,y:850}},{id:2,attacker:true,start:{x:1500,y:350}},
    {id:3,attacker:true,start:{x:1700,y:1250}},{id:4,attacker:true,start:{x:800,y:1350}},
    {id:5,attacker:false,start:{x:1000,y:650}},{id:6,attacker:false,start:{x:1800,y:750}}]};
const viewports=[{name:'phone',width:390,height:844,touch:true},{name:'desktop',width:1440,height:1000,touch:false}];
const controlsDefinition={...definition,width:6000,height:4000,tick_limit:70,
  actors:[{id:1,attacker:true,start:{x:1600,y:2000}},{id:2,attacker:true,start:{x:3000,y:1500}},
    {id:3,attacker:true,start:{x:3200,y:2700}},{id:4,attacker:true,start:{x:1300,y:2800}},
    {id:5,attacker:false,start:{x:5500,y:100}},{id:6,attacker:false,start:{x:5500,y:3900}}]};

export async function verifyPlayerSchool3d(browser,base,artifacts){
  const origin=new URL(base).origin;
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(origin).hostname),'Only an isolated loopback app is allowed');
  await mkdir(artifacts,{recursive:true});
  const report={kind:'actual-app-synthetic-school-api',route:'/app?tab=traininghub',checks:[],screenshots:[],failures:[],contexts:[]};

  async function createApp(viewport,options={}){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},
      isMobile:viewport.touch,hasTouch:viewport.touch,deviceScaleFactor:1,locale:'el-GR',
      timezoneId:'Asia/Nicosia',colorScheme:'dark',reducedMotion:options.reducedMotion??'reduce'});
    const state={name:options.name??viewport.name,phase:'bootstrap',completed:false,activeRole:'player',starts:0,reads:0,
      submissions:[],requests:[],errors:[],consoleErrors:[],httpFailures:[],expectedHttpFailures:[],unhandled:[],run:null,blockedImports:0};
    let runTime=+now;
    const roles=options.roles??['player'];
    let releaseImport=()=>{};
    const importGate=options.delayImport?new Promise(resolve=>{releaseImport=resolve;}):Promise.resolve();
    const token=()=>`synthetic-school-${state.activeRole}`;
    const scenario=structuredClone(options.definition??definition);
    const identity=()=>({id:uuid(state.activeRole==='player'?1:101),phone:'+35700000000',role:state.activeRole,name:'Alex',
      platform:'Web/PWA',created_at:'2026-09-01T08:00:00Z',last_login:now.toISOString(),available_roles:roles,
      current_role_available:true,avatar_url:null,team_id:null,academy_group_ids:[],linked_player_ids:[]});
    const currentUnit=()=>({status:'released',assignment_id:uuid(3),unit_version_id:uuid(4),unit_number:3,
      released_at:'2026-12-14T08:00:00Z',locale:'el',objective:'Βρες τον χώρο και δώσε τη σωστή πάσα.',estimated_minutes:8,
      lesson:{title:'Βλέπω, σκέφτομαι, πασάρω',body:'Κοίτα γύρω σου πριν δεχτείς την μπάλα.\n\nΆνοιξε το σώμα σου και βρες τον ελεύθερο συμπαίκτη.',revision_id:uuid(5)},
      lesson_completed_at:state.completed?now.toISOString():null,assessment:null,
      clock:{practice_at:'2026-12-14T08:00:00Z',quiz_at:'2026-12-18T08:00:00Z',next_at:'2026-12-21T08:00:00Z',quiz_ready:false,next_ready:false}});
    await context.addInitScript(({roles,fullscreenDenied})=>{
      if (!localStorage.getItem('mobile_token')) localStorage.setItem('mobile_token','synthetic-school-player');
      localStorage.setItem('mobile_available_roles',JSON.stringify(roles));
      if(fullscreenDenied)Object.defineProperty(HTMLElement.prototype,'requestFullscreen',{configurable:true,
        value:()=>Promise.reject(new DOMException('Isolated unsupported fullscreen fixture','NotSupportedError'))});
    },{roles,fullscreenDenied:options.fullscreenDenied??false});
    if(options.observeBrand||options.observeRoof||options.observeUpper)await context.addInitScript(observeFootballClubBrand);
    if(options.observeDefaultFrames){
      assert.ok(!options.observeBrand&&!options.observeRoof&&!options.observeUpper&&!options.observeBroadcast,
        'The default-context diagnostic must not use a buffer-preserving observer');
      await context.addInitScript(()=>{
        globalThis.__schoolDefaultFrames={sequence:0,phase:'prepare',events:[],trimmed:0,
          errors:[],errorCount:0,frames:[],missed:[],arm:null};
      });
    }
    if(options.observeNativeLifecycle){
      assert.ok(options.nativeTimers&&!options.observeDefaultFrames&&!options.observeBrand&&!options.observeRoof&&
        !options.observeUpper&&!options.observeBroadcast,'Native lifecycle observation must remain passive and exclusive');
      await context.addInitScript(()=>{
        globalThis.__schoolNativeLifecycle={sequence:0,phase:'prepare',events:[],trimmed:0,errors:[],errorCount:0};
      });
    }
    await context.route('**/*',async route=>{
      const request=route.request(),url=new URL(request.url()),endpoint=url.pathname;
      const send=(status,body)=>route.fulfill({status,contentType:'application/json',headers:{'Cache-Control':'private, no-store'},body:JSON.stringify(body)});
      if(url.origin!==origin)return route.abort();
      if(/\/football-iq-scene(?:\.ts|-[^/]+\.js)$/.test(endpoint)){
        await importGate;
        if(options.blockImport){state.blockedImports++;return route.abort('failed');}
        if(options.observeNativeLifecycle){
          const reply=await route.fetch({maxRedirects:0});
          assert.ok(reply.ok(),'The real native-timer scene module must load');
          let source=await reply.text();
          const anchors={
            render:/function render\(now\s*=\s*performance\.now\(\)\)\s*\{/g,
            resize:/function resize\(\)\s*\{([\s\S]*?)\n\s*\}\s*\n\s*function pick\(/g,
            request:/function runLoop\(\)\s*\{/g,
            start:/renderer\.setAnimationLoop\(render\);/g,
            stop:/renderer\.setAnimationLoop\(null\);/g,
            draw:/renderer\.render\(scene,\s*camera\);/g
          };
          for(const [name,anchor] of Object.entries(anchors))
            assert.equal([...source.matchAll(anchor)].length,1,'One native lifecycle anchor: '+name);
          assert.ok(!source.includes('observeNativeLifecycleEvent'),'The isolated observer name is not in product source');
          source=source.replace(anchors.render,entry=>`
            function observeNativeLifecycleEvent(kind){
              try{
                const probe=globalThis.__schoolNativeLifecycle;if(!probe)return;
                const event={kind,sequence:++probe.sequence,phase:probe.phase,time:performance.now(),mode,
                  tick:currentFrame?.tick??null,alive,failed,visible,paused,loopRunningFlag:loopRunning,
                  canvasWidth:canvas.width,canvasHeight:canvas.height,
                  ...(kind==='draw'?{calls:renderer.info.render.calls}:{})};
                if(probe.events.length===512){probe.events.shift();probe.trimmed++;}
                probe.events.push(event);
              }catch(error){
                try{
                  const probe=globalThis.__schoolNativeLifecycle;
                  if(probe){probe.errorCount++;if(probe.errors.length<8)probe.errors.push(String(error));}
                }catch{/* Observer failure cannot change the application path. */}
              }
            }
            ${entry}
          `);
          source=source.replace(anchors.resize,(_,body)=>`function resize(){
            observeNativeLifecycleEvent('resize-enter');
            try{${body}}
            finally{observeNativeLifecycleEvent('resize-exit');}
          }
          function pick(`);
          source=source.replace(anchors.request,entry=>entry+"observeNativeLifecycleEvent('loop-request');");
          source=source.replace(anchors.start,call=>call+"observeNativeLifecycleEvent('loop-start-call');");
          source=source.replace(anchors.stop,call=>call+"observeNativeLifecycleEvent('loop-stop-call');");
          source=source.replace(anchors.draw,call=>call+"observeNativeLifecycleEvent('draw');");
          // The app flag and setAnimationLoop call are observations, not proof
          // that Chromium has a pending RAF. No pixels or display buffers are read.
          return route.fulfill({response:reply,body:source});
        }
        if(options.observeDefaultFrames){
          const reply=await route.fetch({maxRedirects:0});
          assert.ok(reply.ok(),'The real default-context scene module must load');
          let source=await reply.text();
          const draw=/renderer\.render\(scene,\s*camera\);/g;
          const resize=/renderer\.setSize\(Math\.round\(rect\.width\),\s*Math\.round\(rect\.height\),\s*false\);/g;
          assert.equal([...source.matchAll(draw)].length,1,'One unchanged native draw site');
          assert.equal([...source.matchAll(resize)].length,1,'One native canvas resize site');
          // Only this isolated response is observed. No context options,
          // render calls, clocks or animation-loop decisions are changed.
          source=source.replace(draw,drawCall=>drawCall+`
            {
              const probe=globalThis.__schoolDefaultFrames;
              if(probe)try{
                const entry={kind:'draw',sequence:++probe.sequence,phase:probe.phase,time:now,
                  mode,tick:currentFrame?.tick??null,calls:renderer.info.render.calls,
                  position:camera.position.toArray(),aspect:camera.aspect,
                  canvasWidth:canvas.width,canvasHeight:canvas.height};
                if(probe.events.length===128){probe.events.shift();probe.trimmed++;}
                probe.events.push(entry);
                if(probe.arm?.mode===mode){
                  const arm=probe.arm;probe.arm=null;
                  if(probe.frames.length>=2)throw new Error('Native diagnostic frame budget exceeded');
                  const gl=renderer.getContext();
                  const frame={...entry,id:arm.id,width:gl.drawingBufferWidth,height:gl.drawingBufferHeight,
                    contextLost:gl.isContextLost(),preserveDrawingBuffer:gl.getContextAttributes()?.preserveDrawingBuffer??null,
                    boundFramebuffer:gl.getParameter(gl.FRAMEBUFFER_BINDING)!==null,pixels:[],colours:0,png:null};
                  probe.frames.push(frame);
                  if(frame.contextLost||frame.boundFramebuffer||frame.width<1||frame.height<1)
                    throw new Error('Native diagnostic has no readable default framebuffer');
                  const pixel=new Uint8Array(4),colours=new Set();
                  for(const y of [.2,.35,.5,.65,.8])for(const x of [.2,.35,.5,.65,.8]){
                    gl.readPixels(Math.floor(x*(frame.width-1)),Math.floor(y*(frame.height-1)),1,1,
                      gl.RGBA,gl.UNSIGNED_BYTE,pixel);
                    frame.pixels.push([...pixel]);colours.add([...pixel].join(','));
                  }
                  frame.colours=colours.size;frame.png=canvas.toDataURL('image/png');
                }
              }catch(error){
                probe.errorCount++;if(probe.errors.length<8)probe.errors.push('draw: '+String(error));
              }
            }
          `);
          source=source.replace(resize,resizeCall=>resizeCall+`
            {
              const probe=globalThis.__schoolDefaultFrames;
              if(probe)try{
                const entry={kind:'resize',sequence:++probe.sequence,phase:probe.phase,time:performance.now(),
                  mode,quality:graphicsQuality,cssWidth:rect.width,cssHeight:rect.height,
                  dpr:window.devicePixelRatio,canvasWidth:canvas.width,canvasHeight:canvas.height};
                if(probe.events.length===128){probe.events.shift();probe.trimmed++;}
                probe.events.push(entry);
              }catch(error){
                probe.errorCount++;if(probe.errors.length<8)probe.errors.push('resize: '+String(error));
              }
            }
          `);
          return route.fulfill({response:reply,body:source});
        }
        if(options.observeUpper){
          const reply=await route.fetch({maxRedirects:0});
          assert.ok(reply.ok(),'The real scene module must load');
          let source=await reply.text();
          const enabled=/upperDeck:\s*true/g,draw=/renderer\.render\(scene,\s*camera\);/g;
          assert.equal([...source.matchAll(enabled)].length,1,'One Football IQ deck opt-in');
          assert.equal([...source.matchAll(draw)].length,1,'One final native draw site');
          // The paired control is same scene, preset, fixture and viewport;
          // only this loopback response suppresses the premium opt-in.
          if(options.noUpper)source=source.replace(enabled,'upperDeck:false');
          source=source.replace(draw,drawCall=>`{
            const decks=scene.children.filter(child=>child.name.startsWith('Stadium upper deck '));
            const backings=scene.children.filter(child=>child.name.startsWith('Stadium backing '));
            const meshes=[...decks,...backings].flatMap(group=>group.children),drawn=new Set();
            const callbacks=meshes.map(mesh=>mesh.onBeforeRender);
            meshes.forEach((mesh,index)=>{mesh.onBeforeRender=function(...args){
              if(args[2]===camera)drawn.add(mesh.parent.name);
              return callbacks[index].apply(this,args);
            };});
            ${drawCall}
            meshes.forEach((mesh,index)=>{mesh.onBeforeRender=callbacks[index];});
            const trace=globalThis.__stadiumUpperFrames??=[];
            if(trace.length<160){
              const points=[ball.getWorldPosition(new THREE.Vector3()),...Array.from(models.values(),model=>
                model.pick.getWorldPosition(new THREE.Vector3())),new THREE.Vector3(fieldWidth/2-.27,.8,0)];
              const targets=points.filter(point=>{
                const ndc=point.clone().project(camera);
                return Math.max(Math.abs(ndc.x),Math.abs(ndc.y),Math.abs(ndc.z))<1;
              });
              const visible=[...decks,...backings].filter(group=>group.visible);
              const blocked=targets.some(point=>{
                const delta=point.clone().sub(camera.position);
                return new THREE.Raycaster(camera.position,delta.clone().normalize(),.08,delta.length())
                  .intersectObjects(visible,true).length>0;
              });
              trace.push({mode,pose:camera.position.toArray(),aspect:camera.aspect,total:decks.length,
                backingTotal:backings.length,backingDrawn:[...drawn].filter(name=>name.startsWith('Stadium backing ')),
                drawn:[...drawn].filter(name=>name.startsWith('Stadium upper deck ')),
                endDrawn:[...drawn].filter(name=>name.startsWith('Stadium upper deck end ')),
                calls:renderer.info.render.calls,triangles:renderer.info.render.triangles,
                textures:renderer.info.memory.textures,hasDeckMap:meshes.some(mesh=>!!mesh.material.map),
                targets:targets.length,blocked});
            }
          }`);
          return route.fulfill({response:reply,body:source});
        }
        if(options.observeRoof){
          const reply=await route.fetch({maxRedirects:0});
          assert.ok(reply.ok(),'The real scene module must load');
          const source=await reply.text(),draw=/renderer\.render\(scene,\s*camera\);/g;
          assert.equal([...source.matchAll(draw)].length,1,'Expected one native scene draw site');
          const observed=source.replace(draw,drawCall=>`{
            const roofs=scene.children.filter(child=>child.name.startsWith('Stadium roof '));
            const eaves=scene.getObjectByName('Stadium eaves'),drawn=[],overhead=[...roofs,eaves];
            const original=overhead.map(piece=>piece.onBeforeRender);
            overhead.forEach((piece,index)=>{piece.onBeforeRender=function(...args){
              if(args[2]===camera)drawn.push(piece.name);
              return original[index].apply(this,args);
            };});
            ${drawCall}
            overhead.forEach((piece,index)=>{piece.onBeforeRender=original[index];});
            const trace=globalThis.__stadiumRoofFrames??=[];
            if(trace.length<160){
              const visibleBackings=scene.children.filter(child=>child.name.startsWith('Stadium backing ')&&child.visible);
              const points=[ball.getWorldPosition(new THREE.Vector3()),models.get(1).pick.getWorldPosition(new THREE.Vector3()),
                new THREE.Vector3(-fieldWidth/2+.27,.9,0)];
              const hits=points.map(point=>{
                const delta=point.clone().sub(camera.position);
                const ray=new THREE.Raycaster(camera.position,delta.clone().normalize(),.08,delta.length());
                return {roof:ray.intersectObjects(roofs,false).map(hit=>hit.object.name),
                  eaves:ray.intersectObject(eaves,false).map(hit=>hit.instanceId),
                  backing:ray.intersectObjects(visibleBackings,true).map(hit=>hit.object.parent.name)};
              });
              const trim=new THREE.Matrix4(),eaveCentres=[];
              for(let i=0;i<eaves.count;i++){eaves.getMatrixAt(i,trim);eaveCentres.push([trim.elements[12],trim.elements[14]]);}
              trace.push({mode,pose:camera.position.toArray(),aspect:camera.aspect,calls:renderer.info.render.calls,
                hidden:roofs.filter(roof=>!roof.visible).map(roof=>roof.name),drawn,hits,eaveCentres,
                led:scene.children.filter(child=>child.name.startsWith('Stadium LED ')&&child.visible).length});
            }
          }`);
          return route.fulfill({response:reply,body:observed});
        }
        if(options.observeBroadcast){
          // This loopback-only Vite response is never shipped. Keep the
          // native draw intact and observe its actual locals after it returns.
          const reply=await route.fetch({maxRedirects:0});
          assert.ok(reply.ok(),'The real scene module must load');
          const source=await reply.text();
          const draw=/renderer\.render\(scene,\s*camera\);/g;
          assert.equal([...source.matchAll(draw)].length,1,'Expected one native scene draw site');
          const observed=source.replace(draw,drawCall=>drawCall+`
            if(mode==='broadcast'&&ball&&currentFrame&&
              (globalThis.__schoolBroadcastFrames??=[]).length<256){
              const centre=ball.getWorldPosition(new THREE.Vector3());
              const ndc=centre.clone().project(camera);
              const legacy=new THREE.PerspectiveCamera(camera.fov,camera.aspect,camera.near,camera.far);
              legacy.position.copy(legacyPosition);legacy.lookAt(cameraLook);legacy.updateMatrixWorld();
              const bounds=[];
              for(const x of [-.12,.12])for(const z of [-.12,.12]){
                for(const y of [Math.max(0,centre.y-.12),centre.y+.12]){
                  bounds.push(new THREE.Vector3(centre.x+x,y,centre.z+z).project(camera).toArray());
                }
              }
              const receiver=models.get(4)?.pick.position.clone().project(camera).toArray();
              globalThis.__schoolBroadcastFrames.push({
                time:now,elapsed:now-transitionAt,delta,amount,tick:currentFrame.tick,
                carrier:ballCarrier,position:camera.position.toArray(),desired:desiredCamera.toArray(),
                ball:centre.toArray(),ndc:ndc.toArray(),draws:renderer.info.render.calls,
                adapted:flightFramed,look:renderLook.toArray(),legacyLook:cameraLook.toArray(),legacyPosition:legacyPosition.toArray(),
                desiredFlight:flightDesiredPosition.toArray(),legacyNdc:centre.clone().project(legacy).toArray(),
                aspect:camera.aspect,bounds,receiver,
                lod:[...models.values()].map(model=>({id:model.actor.id,
                  final:camera.position.distanceTo(model.group.position),legacy:legacyPosition.distanceTo(model.group.position),
                  near:model.mesh.visible,far:model.distantMesh.visible,face:model.face.visible,
                  sharedJersey:model.mesh.material[2].map===model.distantMesh.material[2].map,
                  centre:model.pick.position.clone().project(camera).toArray(),
                  root:model.group.position.toArray(),pace:model.pace,phase:model.phase}))
              });
            }
          `);
          return route.fulfill({response:reply,body:observed});
        }
      }
      if(endpoint==='/api/public/site')return send(200,{organization_id:'lefteria_fc_academy',
        club:{organization_id:'lefteria_fc_academy',name:'ΛΕΥΤΕΡΙΑ FC ACADEMY',logo_url:'/mobile/club-logo.png'}});
      if(!endpoint.startsWith('/api/mobile/'))return route.continue();
      state.requests.push({method:request.method(),endpoint});
      if(request.headers().authorization!=='Bearer '+token()){
        // A notification request already in flight can carry the old role's
        // revoked bearer. This denial must not clear the new role's identity.
        if(roles.some(role=>request.headers().authorization===`Bearer synthetic-school-${role}`))
          state.expectedHttpFailures.push({status:401,endpoint});
        return send(401,{code:'invalid_bearer'});
      }
      if(endpoint==='/api/mobile/auth/me'&&request.method()==='GET')return send(200,identity());
      if(endpoint==='/api/mobile/auth/switch-role'&&request.method()==='POST'){
        const {role}=request.postDataJSON();assert.ok(roles.includes(role));state.activeRole=role;
        return send(200,{token:token(),user:identity(),role,available_roles:roles});
      }
      if(endpoint==='/api/mobile/app/notifications/unread-summary')return send(200,{unread_count:0,
        announcements:{enabled:true,unread_count:0},group_messages:{enabled:true,unread_count:0},private_messages:{enabled:false,unread_count:0}});
      if(endpoint==='/api/mobile/polls')return send(200,[]);
      if(endpoint==='/api/mobile/family')return send(200,{children:[]});
      if(endpoint==='/api/mobile/profile/matchday-awards')return send(200,{offset:0,has_more:false,items:[],attendance_achievements:[],celebrations:[],
        collection:Object.entries(achievementDefinitions).map(([code,item])=>({organization_id:'lefteria_fc_academy',player_id:uuid(1),player_name:'Alex',
          code,target:item.target,progress:0,earned:false,match_evidence:null})),
        verified_statistics:[{organization_id:'lefteria_fc_academy',player_id:uuid(1),player_name:'Alex',
          statistics:{verified_matches:0,appearances:0,minutes_played:0,goals:0,assists:0,first_match_date:null,last_match_date:null}}]});
      if(endpoint==='/api/mobile/hub/training-enrollment')return send(200,{status:'enrolled',created:false,learner_id:uuid(2),
        started_at:'2026-09-01T08:00:00Z',policy_version:1,age_band:'U12',verified_position:'all',classification_changed:false,
        classrooms:[{topic:'passing',locale:'el',reviewed_lessons:6}]});
      if(endpoint==='/api/mobile/hub/training-achievements')return send(200,{status:'available',catalog_version:1,items:[
        {code:'first_lesson',target:1,progress:1,earned:true},{code:'first_assessment',target:1,progress:1,earned:true},
        {code:'learning_consistency',target:4,progress:2,earned:false},{code:'football_scholar',target:10,progress:2,earned:false},
        {code:'first_football_iq',target:1,progress:1,earned:true},{code:'football_iq_explorer',target:5,progress:1,earned:false},
        {code:'football_iq_scholar',target:10,progress:1,earned:false}]});
      if(endpoint==='/api/mobile/hub/training-achievements/celebrations')return send(200,{status:'available',catalog_version:1,pending:[]});
      if(endpoint==='/api/mobile/hub/football-iq/passing/recommendation')return send(200,{status:'current_unit_first',policy_version:1});
      if(endpoint==='/api/mobile/hub/football-iq/passing/cohort-demand')return send(200,{status:'unavailable'});
      if(endpoint==='/api/mobile/hub/football-iq/passing/history')return send(200,{status:'available',window_days:30,sample_limit:100,samples:[
        {scenario_version_id:uuid(41),rule_version:1,completed_runs:2,substantial_runs:0,opportunities:8,received:7,intercepted:1,
          decision_points:9,execution_points:14,evidence_status:'sufficient',decision_percent:56,execution_percent:88}]});
      if(endpoint==='/api/mobile/hub/training-delivery'&&request.method()==='POST'){
        const body=request.postDataJSON();
        if(body.operation==='read_auto_release')return send(200,{status:'auto_release_preferences',available:false,enabled:false});
        if(body.operation==='complete'){
          assert.deepEqual(body,{operation:'complete',assignment_id:uuid(3),unit_version_id:uuid(4)});state.completed=true;
        }
        if(['read','complete'].includes(body.operation))return send(200,currentUnit());
      }
      if(endpoint==='/api/mobile/hub/football-iq/passing'&&request.method()==='POST'){
        const body=request.postDataJSON();
        assert.equal(body.assignment_id,uuid(3));assert.equal(body.unit_version_id,uuid(4));
        if(body.operation==='start'){
          assert.equal(state.completed,true,'Practice cannot precede explicit lesson completion');
          assert.deepEqual(Object.keys(body).sort(),['assignment_id','operation','request_id','unit_version_id']);
          assert.match(body.request_id,/^[0-9a-f-]{36}$/i);state.starts++;
          state.run={status:'issued',run_id:uuid(40+state.starts),scenario_version_id:uuid(41),fingerprint:'a'.repeat(64),
            definition:scenario,title:'Βρες την ελεύθερη πάσα',objective:'Δημιούργησε χώρο και διάλεξε τον ελεύθερο συμπαίκτη.',
            issued_at:new Date(runTime-1000).toISOString(),expires_at:new Date(runTime+(options.expiresIn??600000)).toISOString()};
          return send(200,state.run);
        }
        assert.deepEqual(body,{operation:'read',assignment_id:uuid(3),unit_version_id:uuid(4),run_id:state.run?.run_id});
        state.reads++;return send(200,state.run);
      }
      if(endpoint==='/api/mobile/hub/football-iq/passing/submit'&&request.method()==='POST'){
        const body=request.postDataJSON();
        assert.deepEqual(Object.keys(body).sort(),['assignment_id','commands','run_id','unit_version_id']);
        assert.equal(body.assignment_id,uuid(3));assert.equal(body.unit_version_id,uuid(4));assert.equal(body.run_id,state.run?.run_id);
        state.submissions.push(body);const replay=replayPassing(scenario,body.commands);assert.equal(replay.finished,true);
        const evidence=replay.evidence;
        return send(200,{status:'completed',run_id:state.run.run_id,rule_version:1,ticks:body.commands.length,
          opportunities:evidence.length,received:evidence.filter(e=>e.outcome==='received').length,
          intercepted:evidence.filter(e=>e.outcome==='intercepted').length,
          decision_points:evidence.reduce((sum,e)=>sum+e.decision_points,0)+(state.submissions.length===1?1:0),
          execution_points:evidence.reduce((sum,e)=>sum+e.execution_points,0),completed_at:new Date(+now+30000).toISOString()});
      }
      state.unhandled.push({method:request.method(),endpoint});return send(503,{code:'isolated_fixture_unavailable'});
    });
    const page=await context.newPage();
    page.setDefaultTimeout(30000);page.setDefaultNavigationTimeout(45000);
    if(options.nativeTimers){
      try{
        state.nativeTiming=await page.evaluate(()=>({browserEpochMs:Date.now(),
          clockShimPresent:typeof globalThis.__pwClock!=='undefined',dateIsFake:Date.isFake===true}));
        runTime=state.nativeTiming.browserEpochMs;
        state.nativeTiming.fixtureEpochMs=+now;state.nativeTiming.fixtureDeltaMs=runTime-(+now);
      }catch(error){state.nativeTiming={anchorError:String(error)};}
    }else{
      await page.clock.install({time:now});await page.clock.pauseAt(new Date(+now+1));
    }
    page.on('pageerror',error=>state.errors.push(error.message));
    page.on('console',message=>{if(message.type()==='error')state.consoleErrors.push(message.text());});
    page.on('response',response=>{if(response.status()>=400)state.httpFailures.push({status:response.status(),endpoint:new URL(response.url()).pathname});});
    await page.goto(origin+'/app?tab=traininghub',{waitUntil:'networkidle'});
    await page.getByTestId('training-weekly-learning').waitFor({state:'visible',timeout:30000});
    await page.evaluate(()=>document.fonts.ready);
    return {context,page,state,scenario,viewport,releaseImport,nativeTimers:options.nativeTimers===true,
      screenshotAnimations:options.screenshotAnimations??'allow',nativeStartedAt:options.nativeStartedAt};
  }

  const pitch=app=>app.page.getByTestId('football-iq-pitch');
  const scene=app=>app.page.getByTestId('football-iq-scene');
  function phase(app,label){app.state.phase=label;console.log('Player school '+app.state.name+': '+label);}
  const tick=async app=>Number(await pitch(app).getAttribute('data-tick'));
  async function expectTick(app,value,message){assert.equal(await tick(app),value,message);}
  async function advance(app,ms){
    assert.ok(!app.nativeTimers,'A native-timer diagnostic must never access the Playwright clock');
    await app.page.clock.runFor(ms);
  }
  async function capture(app,name,element,animations='allow'){
    const file=path.join(artifacts,`player-school-${name}.png`);
    if(element)await element.evaluate(node=>node.scrollIntoView({block:'center',inline:'nearest',behavior:'instant'}));
    // Capture the live 3D frame at page level. Locator.screenshot waits for a
    // continuously rendered canvas to become stable, which can never happen.
    await app.page.screenshot({path:file,fullPage:false,animations,timeout:60_000});
    report.screenshots.push(file);return file;
  }
  async function saveNativePng(name,url){
    assert.ok(url?.startsWith('data:image/png;base64,'));
    const file=path.join(artifacts,'player-school-'+name+'.png');
    await writeFile(file,Buffer.from(url.split(',')[1],'base64'));report.screenshots.push(file);return file;
  }
  async function captureNativeCanvas(name,canvas){
    assert.ok(await canvas.evaluate(node=>node.getContext('webgl2')?.getContextAttributes()?.preserveDrawingBuffer),
      'The test capture preserves an actual submitted display buffer');
    await saveNativePng(name,await canvas.evaluate(node=>node.toDataURL('image/png')));
  }
  async function geometry(app){
    const value=await app.page.evaluate(()=>({viewport:innerWidth,width:document.documentElement.scrollWidth}));
    assert.ok(value.width<=value.viewport,`Page overflow: ${JSON.stringify(value)}`);
    const actual=await app.page.locator('[data-testid^="bottom-tab-"]').evaluateAll(nodes=>nodes.map(node=>({id:node.dataset.testid,width:node.getBoundingClientRect().width,height:node.getBoundingClientRect().height})));
    assert.deepEqual(actual.map(item=>item.id),['home','calendar','traininghub','team','profile'].map(tab=>'bottom-tab-'+tab));
    assert.ok(actual.every(item=>item.width>=44&&item.height>=44),'Primary destinations retain 44px targets');
    assert.equal(await app.page.getByTestId('bottom-tab-traininghub').getAttribute('aria-current'),'page');
    assert.equal(await app.page.getByTestId('mobile-create-post').count(),0,'School has no sixth player action');
  }
  async function openGame(app){
    if(!app.state.completed)await app.page.getByRole('button',{name:'Ολοκλήρωσα το μάθημα',exact:true}).click();
    await app.page.getByTestId('training-football-iq-start').click();
    await pitch(app).waitFor();
    await app.page.waitForFunction(()=>['ready','fallback'].includes(document.querySelector('[data-testid="football-iq-scene"]')?.getAttribute('data-renderer')));
    return await scene(app).getAttribute('data-renderer');
  }
  // Desktop uses a frozen fixture clock and the app's fixed shell header.
  // A control can be inside the viewport yet covered by that header after
  // aiming at the canvas. Scroll it into a genuinely clickable position,
  // then use native mouse input (never force a click or dispatch a DOM event).
  async function clickSchoolControl(app,control,diagnosticKey){
    if(app.viewport.touch){await control.click();return;}
    await control.waitFor({state:'visible'});
    assert.ok(await control.isEnabled(),'School control must be enabled');
    const measured=await control.evaluate(node=>{
      function measure(){
        const rect=node.getBoundingClientRect();
        const x=rect.left+rect.width/2,y=rect.top+rect.height/2;
        const target=document.elementFromPoint(x,y);
        return {x,y,inside:x>=0&&x<innerWidth&&y>=0&&y<innerHeight,
          fullyVisible:rect.top>=0&&rect.left>=0&&rect.bottom<=innerHeight&&rect.right<=innerWidth,
          reachable:!!target&&node.contains(target),obstruction:target?.tagName,
          rect:{top:rect.top,bottom:rect.bottom,left:rect.left,right:rect.right},
          viewport:{width:innerWidth,height:innerHeight},
          id:node.getAttribute('data-testid')??node.getAttribute('aria-label')};
      }
      const before=measure();
      let after=before;
      if(!before.inside||!before.reachable||!before.fullyVisible){
        node.scrollIntoView({block:'center',inline:'nearest',behavior:'instant'});
        after=measure();
      }
      return {before,after};
    });
    if(diagnosticKey)app.state[diagnosticKey]=measured;
    const hit=measured.after;
    assert.ok(hit.inside&&hit.reachable,'School control must receive the real pointer: '+JSON.stringify(measured));
    await app.page.mouse.click(hit.x,hit.y);
  }
  async function camera(app,mode,settle){
    await clickSchoolControl(app,app.page.getByTestId('football-iq-camera-'+mode));
    assert.equal(await scene(app).getAttribute('data-camera'),mode);
    assert.equal(await app.page.getByTestId('football-iq-camera-'+mode).getAttribute('aria-pressed'),'true');
    if(settle)await settle('camera-'+mode);else await advance(app,16);
  }
  async function touch(app,type,points){
    app.touchSession??=await app.context.newCDPSession(app.page);
    await app.touchSession.send('Input.dispatchTouchEvent',{type,touchPoints:points});
  }
  async function beginStick(app,x=.95,y=.5){
    const stick=app.page.getByTestId('football-iq-stick');
    await stick.scrollIntoViewIfNeeded();
    const box=await stick.boundingBox();assert.ok(box);
    const centre={id:1,x:box.x+box.width/2,y:box.y+box.height/2,radiusX:5,radiusY:5,force:1};
    const held={...centre,x:box.x+box.width*x,y:box.y+box.height*y};
    await touch(app,'touchStart',[centre]);await touch(app,'touchMove',[held]);
    assert.equal(await pitch(app).getAttribute('data-held'),'stick','Real captured touch owns steering');
    return held;
  }
  async function endStick(app){
    await touch(app,'touchEnd',[]);
    assert.equal(await pitch(app).getAttribute('data-held'),'none');
  }
  async function controlsGeometry(app){
    const boxes=await app.page.locator('[data-testid="football-iq-stick"], [data-testid="football-iq-pass"], [data-testid="football-iq-target-next"], [data-testid^="football-iq-camera-"], [data-testid="football-iq-toggle-pause"], [data-testid="football-iq-fullscreen"], [aria-label="Κλείσιμο άσκησης"]').evaluateAll(nodes=>
      nodes.map(node=>{const b=node.getBoundingClientRect();return {id:node.dataset.testid??node.getAttribute('aria-label'),x:b.x,y:b.y,width:b.width,height:b.height};}));
    const touch=app.viewport.touch;
    assert.equal(await pitch(app).getAttribute('data-input-mode'),touch?'touch':'keyboard-mouse');
    const cameras=['broadcast','tactical','follow','touchline','goal','player'];
    const expected=[
      ...cameras.map(id=>'football-iq-camera-'+id),
      'football-iq-toggle-pause','football-iq-fullscreen','Κλείσιμο άσκησης',
      ...(touch?['football-iq-stick','football-iq-pass','football-iq-target-next']:[])
    ];
    assert.deepEqual(boxes.map(box=>box.id).sort(),expected.sort(),
      'All six cameras and shell controls appear once, with gameplay buttons only for touch');
    for(const id of ['football-iq-stick','football-iq-pass','football-iq-target-next']){
      assert.equal(await app.page.getByTestId(id).count(),touch?1:0,id+' must not exist on a mouse/keyboard desktop');
    }
    for(const box of boxes){
      assert.ok(box.width>=44&&box.height>=44,`${box.id} is a real 44px touch target`);
      assert.ok(box.x>=0&&box.y>=0&&box.x+box.width<=app.viewport.width+1&&box.y+box.height<=app.viewport.height+1,
        `${box.id} is inside the ${app.viewport.width}×${app.viewport.height} viewport: ${JSON.stringify(box)}`);
    }
    const stick=boxes.find(b=>b.id==='football-iq-stick'),pass=boxes.find(b=>b.id==='football-iq-pass');
    if(touch)assert.ok(stick.x+stick.width<=pass.x,'The thumbstick and pass button have separate hit areas');
    assert.equal(await app.page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),true);
  }
  async function immersiveKeyboard(app,settle){
    phase(app,'unsupported fullscreen keyboard containment');
    const toggle=app.page.getByTestId('football-iq-fullscreen');
    await toggle.click();
    if(settle)await settle('immersive-enter');else await advance(app,16);
    assert.equal(await toggle.getAttribute('aria-pressed'),'true');
    assert.equal(await app.page.evaluate(()=>document.fullscreenElement===null),true,'Fixture exercises CSS immersive fallback');
    const focusInside=()=>pitch(app).evaluate(node=>node.contains(document.activeElement));
    assert.equal(await focusInside(),true,'Immersive mode takes focus inside the visible game');
    for(const key of ['Shift+Tab','Tab'])for(let i=0;i<12;i++){
      await app.page.keyboard.press(key);
      const focused=await app.page.evaluate(()=>({tag:document.activeElement?.tagName,
        testid:document.activeElement?.getAttribute('data-testid'),label:document.activeElement?.getAttribute('aria-label'),
        text:document.activeElement?.textContent?.trim().slice(0,100)}));
      assert.equal(await focusInside(),true,`Immersive ${key} #${i+1} never reaches hidden shell links; focus=${JSON.stringify(focused)}`);
    }
    await app.page.keyboard.press('Escape');
    assert.equal(await toggle.getAttribute('aria-pressed'),'false','Escape exits CSS immersive mode');
    assert.equal(await toggle.evaluate(node=>document.activeElement===node),true,'Escape restores focus to the fullscreen toggle');
    await expectTick(app,0,'Fullscreen keyboard controls do not advance play');assert.equal(app.state.starts,1);
  }
  async function aim(app,point,{height=0,focus={x:450,y:850}}={}){
    const canvas=app.page.getByTestId('football-iq-canvas');
    await canvas.waitFor({state:'visible'});
    if(app.viewport.touch)await canvas.scrollIntoViewIfNeeded();
    else{
      // The fixture clock is deliberately paused for exact 100ms command
      // assertions. Playwright's stability wait can depend on animation frames
      // that this clock is not advancing (notably after desktop focus/pause).
      // Scroll synchronously without advancing the simulation or retrying input.
      await canvas.evaluate(node=>node.scrollIntoView({block:'center',inline:'nearest',behavior:'instant'}));
    }
    const rect=await canvas.boundingBox();assert.ok(rect);
    const mode=await scene(app).getAttribute('data-camera');
    const pose=footballCameraPose(mode,app.scenario,focus,rect.width/rect.height);
    const view=new PerspectiveCamera(pose.fov,rect.width/rect.height,.08,800);
    view.position.set(pose.position.x,pose.position.y,pose.position.z);
    view.lookAt(pose.target.x,pose.target.y,pose.target.z);view.updateMatrixWorld();
    const world=scenarioToWorld(point,app.scenario),ndc=new Vector3(world.x,height,world.z).project(view);
    assert.ok(Math.abs(ndc.x)<.98&&Math.abs(ndc.y)<.98,'Input target is visible in the selected camera');
    const x=rect.x+(ndc.x+1)*rect.width/2,y=rect.y+(1-ndc.y)*rect.height/2;
    assert.ok(x>=0&&x<app.viewport.width&&y>=0&&y<app.viewport.height,'Input target is inside the viewport');
    const hit=await canvas.evaluate((node,point)=>{
      const target=document.elementFromPoint(point.x,point.y);
      return {onCanvas:target===node,tag:target?.tagName,testid:target?.getAttribute('data-testid')};
    },{x,y});
    assert.ok(hit.onCanvas,'The projected input must hit the real unobstructed canvas: '+JSON.stringify(hit));
    if(app.viewport.touch)await app.page.touchscreen.tap(x,y);else await app.page.mouse.click(x,y);
  }
  async function startMovement(app,target,options){
    const before=await tick(app);await aim(app,target,options);
    await expectTick(app,before+1,'One deliberate grass tap begins one cardinal command immediately');
    assert.equal(await pitch(app).getAttribute('data-moving'),'true');
  }
  async function pauseClearsDestination(app,target,focus){
    await startMovement(app,target,{focus});
    const stoppedAt=await tick(app);
    await clickSchoolControl(app,app.page.getByTestId('football-iq-toggle-pause'));
    assert.equal(await pitch(app).getAttribute('data-paused'),'true');
    assert.equal(await pitch(app).getAttribute('data-moving'),'false');
    await advance(app,1000);await expectTick(app,stoppedAt,'Pause cancels the destination and pending tick');
    await clickSchoolControl(app,app.page.getByTestId('football-iq-toggle-pause'));
    await advance(app,99);await expectTick(app,stoppedAt,'Resume does not catch up time');
    await advance(app,401);await expectTick(app,stoppedAt,'Resume never restarts the discarded destination');
  }
  async function canvasHandle(app){return app.page.getByTestId('football-iq-canvas').elementHandle();}
  async function disposed(handle,app){
    assert.ok(handle);assert.equal(await handle.evaluate(canvas=>canvas.isConnected),false,'Old canvas is detached');
    // Context loss is deliberately scheduled after the unmount/click task.
    // Advance only this isolated fixture's cleanup clock; do not weaken the
    // native click deadline or advance the football simulation before detach.
    if(app.nativeTimers){
      await new Promise(resolve=>setTimeout(resolve,650));
    }else{
      await app.page.clock.runFor(650);
      await new Promise(resolve=>setTimeout(resolve,50));
    }
    assert.equal(await handle.evaluate(canvas=>canvas.getContext('webgl2')?.isContextLost()),true,
      'Unmount releases its WebGL context on the bounded post-event cleanup task');
  }
  async function runCase(name,viewport,options,exercise){
    let app;
    try{
      app=await createApp(viewport,{...options,name});await exercise(app);
      assert.deepEqual(app.state.unhandled,[],'Every requested private endpoint has an explicit isolated fixture');
      assert.deepEqual(app.state.errors,[],'No unhandled browser exceptions');
      assert.deepEqual(app.state.httpFailures,app.state.expectedHttpFailures,'No unexpected HTTP failure');
      const expectedConsole=app.state.consoleErrors.filter(error=>
        options.blockImport&&error==='Failed to load resource: net::ERR_FAILED'||
        app.state.expectedHttpFailures.length&&error==='Failed to load resource: the server responded with a status of 401 (Unauthorized)');
      assert.equal(app.state.consoleErrors.length,expectedConsole.length,'No unexpected browser console error');
      report.checks.push(name);console.log('Player school passed: '+name);
    }catch(error){
      if(app)await capture(app,name+'-failure').catch(()=>{});
      report.failures.push({name,phase:app?.state.phase,error:error.stack??String(error)});console.error('Player school failed: '+name+' ['+app?.state.phase+'] — '+error.message);
    }finally{
      if(app){app.releaseImport();report.contexts.push(app.state);await app.context.close();}
      await writeFile(path.join(artifacts,'player-school-3d-report.json'),JSON.stringify(report,null,2)+'\n');
    }
  }

  async function prepareDefaultCameraCapture(app,capturePrefix=app.viewport.name,beforeFollow,settle){
    const viewport=app.viewport;
    phase(app,'school navigation');
    const welcome=app.page.getByTestId('training-school-welcome');
    await welcome.getByRole('heading',{level:1,name:'Πάμε, Alex!',exact:true}).waitFor();
    await welcome.getByText('U12',{exact:true}).waitFor();
    const crest=welcome.locator('img[src="/mobile/club-logo.png"]');
    await crest.waitFor({state:'visible'});
    await crest.evaluate(image=>image.decode());
    const location=app.page.getByTestId('mobile-club-brand-name');
    await location.waitFor({state:'visible'});
    assert.equal((await location.textContent()).trim(),'Training Hub','The app header identifies the school workspace');
    await geometry(app);
    await app.page.getByRole('heading',{name:'Βλέπω, σκέφτομαι, πασάρω',exact:true}).waitFor();
    assert.equal(app.state.starts,0,'Viewing school cannot issue an attempt');
    await capture(app,capturePrefix+'-school');
    await app.page.getByTestId('training-achievements-open').click();
    await app.page.getByTestId('training-achievements-count').waitFor();
    assert.match(await app.page.getByTestId('training-achievements-count').textContent(),/3\s*\/\s*7/);
    await app.page.getByTestId('training-progress-open').click();
    await app.page.getByTestId('football-iq-progress-summary').waitFor();
    await app.page.getByTestId('training-learning-open').click();
    await app.page.getByTestId('training-weekly-learning').waitFor();
    await app.page.getByTestId('mobile-player-directory').click();
    await app.page.getByTestId('mobile-more-workspace').getByRole('button',{name:'Κατάστημα',exact:true}).click();
    await app.page.waitForURL(url=>url.searchParams.get('tab')==='shop');
    assert.equal(await app.page.getByTestId('mobile-public-screen').getAttribute('data-public-tab'),'shop');
    await app.page.getByTestId('bottom-tab-traininghub').click();
    await app.page.getByTestId('training-weekly-learning').waitFor();
    assert.equal(await openGame(app),'ready','The real run must render 3D');
    assert.equal(await scene(app).getAttribute('data-camera'),'broadcast','The initial camera gives a playable overview');
    phase(app,'shared graphics preferences');
    const quality=app.page.getByTestId('football-iq-graphics-quality');
    assert.equal(await quality.inputValue(),'auto','The safer default has not changed');
    const graphicsCanvas=await canvasHandle(app);
    await verifyFootballGraphicsFramebuffers(app.page,viewport,graphicsCanvas,quality,async preset=>{
      if(settle)await settle('quality-'+preset);else await advance(app,16);
      assert.equal(await quality.inputValue(),preset);
      assert.ok(await graphicsCanvas.evaluate(canvas=>canvas.isConnected),'Graphics changes do not remount a live attempt');
      assert.equal(await scene(app).getAttribute('data-renderer'),'ready');
      await expectTick(app,0,'Graphics changes cannot generate commands');
    });
    await app.page.getByTestId('football-iq-field').focus();
    await immersiveKeyboard(app,settle);
    phase(app,'camera and ground input');
    await expectTick(app,0);
    if(settle)await settle('idle-after-immersive');else await advance(app,1500);
    await expectTick(app,0,'Viewing does not advance game time');
    for(const mode of ['broadcast','player','tactical','follow']){
      if(mode==='follow'&&beforeFollow)await beforeFollow();
      await camera(app,mode,settle);await expectTick(app,0);assert.equal(app.state.starts,1);
    }
  }

  for(const viewport of viewports)await runCase(viewport.name+'-school-play-submit',viewport,{fullscreenDenied:true},async app=>{
    await prepareDefaultCameraCapture(app);
    await capture(app,viewport.name+'-3d-follow',pitch(app));
    await camera(app,'player');await capture(app,viewport.name+'-3d-player',pitch(app));
    await camera(app,'tactical');
    phase(app,'teammate picking and verified submission');
    await startMovement(app,{x:600,y:850});
    if(!viewport.touch)assert.equal(await app.page.getByTestId('football-iq-field').evaluate(node=>document.activeElement===node),true,'Mouse interaction focuses keyboard play');
    await advance(app,99);await expectTick(app,1,'Pointer movement uses a full 100ms cadence');
    await advance(app,1);await expectTick(app,2);
    await advance(app,100);await expectTick(app,3);
    await advance(app,500);await expectTick(app,3,'Arrival stops without excess commands');
    assert.equal(await pitch(app).getAttribute('data-moving'),'false');
    await camera(app,'follow');await pauseClearsDestination(app,{x:1050,y:850},{x:600,y:850});
    await camera(app,'player');await pauseClearsDestination(app,{x:1100,y:850},{x:650,y:850});
    await camera(app,'tactical');
    await aim(app,{x:800,y:1350},{height:.95,focus:{x:700,y:850}});
    await expectTick(app,6,'Picking an actual teammate mesh issues a pass');
    await advance(app,500);await expectTick(app,7,'The existing ball-flight wait completes the selected pass');
    assert.equal(await pitch(app).getAttribute('data-moving'),'false','Passing never resumes an old destination');
    const assist=app.page.getByTestId('football-iq-assisted-controls');
    await clickSchoolControl(app,assist.locator('summary'));
    await clickSchoolControl(app,app.page.getByRole('button',{name:'Περιγραφή γηπέδου',exact:true}));
    assert.match(await app.page.getByTestId('football-iq-field-description').textContent(),/Μπάλα:\s*Συμπαίκτης 4/);
    for(let expected=8;expected<=app.scenario.tick_limit;expected++){
      await clickSchoolControl(app,app.page.getByRole('button',{name:'Αναμονή',exact:true}));await expectTick(app,expected);await advance(app,100);
    }
    assert.equal(app.state.submissions.length,0,'A finished run never submits itself');
    await clickSchoolControl(app,app.page.getByRole('button',{name:'Επιβεβαίωση αποτελέσματος',exact:true}));
    await app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}).waitFor();
    assert.equal(await app.page.getByTestId('football-iq-review-open').count(),0,'Mismatched receipt cannot unlock success/review');
    await clickSchoolControl(app,app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}));
    await app.page.getByTestId('football-iq-review-open').waitFor();
    assert.equal(app.state.submissions.length,2);assert.deepEqual(app.state.submissions[0],app.state.submissions[1],'Retry reuses the exact command stream');
    assert.deepEqual(app.state.submissions[0].commands.slice(0,7),[
      ...Array.from({length:5},(_,i)=>({tick:i+1,action:'move',x:1,y:0,target:0})),
      {tick:6,action:'pass',x:0,y:0,target:4},{tick:7,action:'wait',x:0,y:0,target:0}
    ],'Touch/click controls submit the existing cardinal Rule V1 commands only');
    const oldCanvas=await canvasHandle(app);await clickSchoolControl(app,app.page.getByTestId('football-iq-review-open'));
    await app.page.getByTestId('football-iq-review').waitFor();await disposed(oldCanvas,app);
    assert.equal(app.state.starts,1,'Review/receipt retry never creates another attempt');
    await capture(app,viewport.name+'-verified-review');
  });

  // Keep the original phone/desktop element captures above untouched. These
  // independent desktop cases diagnose display evidence; they do not prove a
  // visual fix merely because an observed or buffer-read frame is populated.
  async function defaultFrameState(app){
    const display=await app.page.evaluate(nativeTimers=>{
      const shell=document.querySelector('[data-testid="football-iq-scene"]');
      const pitch=document.querySelector('[data-testid="football-iq-pitch"]');
      const canvas=document.querySelector('[data-testid="football-iq-canvas"]');
      const rect=canvas?.getBoundingClientRect(),gl=canvas?.getContext('webgl2');
      return {camera:shell?.dataset.camera,renderer:shell?.dataset.renderer,tick:Number(pitch?.dataset.tick),
        viewport:{width:innerWidth,height:innerHeight,dpr:devicePixelRatio,scrollX,scrollY},
        canvas:rect?{x:rect.x,y:rect.y,width:rect.width,height:rect.height,
          pixelWidth:canvas.width,pixelHeight:canvas.height,bufferWidth:gl?.drawingBufferWidth,
          bufferHeight:gl?.drawingBufferHeight,contextLost:gl?.isContextLost()??true,
          preserveDrawingBuffer:gl?.getContextAttributes()?.preserveDrawingBuffer??null}:null,
        sourceObserver:typeof globalThis.__schoolDefaultFrames!=='undefined'||typeof globalThis.__schoolNativeLifecycle!=='undefined',
        ...(nativeTimers?{browserEpochMs:Date.now(),clockShimPresent:typeof globalThis.__pwClock!=='undefined',dateIsFake:Date.isFake===true,
          lifecycleObserver:typeof globalThis.__schoolNativeLifecycle!=='undefined',
          bufferReadObserver:typeof globalThis.__schoolDefaultFrames!=='undefined'}:{})};
    },app.nativeTimers);
    return {...display,runId:app.state.run?.run_id,starts:app.state.starts,submissions:app.state.submissions.length};
  }
  async function defaultViewportCapture(app,mode){
    // Capture first. Reading layout/context metadata afterwards cannot repair
    // the preceding unobserved viewport image.
    const image=await capture(app,app.state.name+'-'+mode+'-viewport');
    app.state.defaultFrameDiagnostic.captures.push({kind:'viewport',mode,image,state:await defaultFrameState(app)});
  }
  async function waitForResumedFixtureFrames(app){
    let watchdog;
    try{
      return await Promise.race([
        app.page.evaluate(()=>new Promise(resolve=>{
          const start=performance.now();let frames=0,request=0,done=false;
          const finish=timedOut=>{
            if(done)return;done=true;clearTimeout(timer);cancelAnimationFrame(request);
            resolve({frames,timedOut,elapsed:performance.now()-start,hostTimeout:false});
          };
          const timer=setTimeout(()=>finish(true),2000);
          const next=()=>{frames++;if(frames===2)finish(false);else request=requestAnimationFrame(next);};
          request=requestAnimationFrame(next);
        })),
        new Promise(resolve=>{watchdog=setTimeout(()=>resolve({frames:0,timedOut:true,hostTimeout:true}),3000);})
      ]);
    }finally{clearTimeout(watchdog);}
  }
  async function markDefaultFrameProbe(app,phase,mode=null){
    await app.page.evaluate(({phase,mode})=>{
      const probe=globalThis.__schoolDefaultFrames;
      if(!probe)throw new Error('The isolated default-frame observer was not installed');
      probe.phase=phase;
      if(mode){if(probe.arm)probe.missed.push(probe.arm.id);probe.arm={id:mode,mode};}
      if(probe.events.length===128){probe.events.shift();probe.trimmed++;}
      probe.events.push({kind:'phase',sequence:++probe.sequence,phase,time:performance.now()});
    },{phase,mode});
  }
  async function saveDefaultFrameDiagnostic(app){
    const diagnostic=app.state.defaultFrameDiagnostic;
    diagnostic.harvestErrors=[];
    async function readAvailable(label,read){
      let watchdog;
      try{
        return await Promise.race([read(),new Promise((resolve,reject)=>{
          watchdog=setTimeout(()=>reject(new Error(label+' exceeded the 3s host deadline')),3000);
        })]);
      }catch(error){diagnostic.harvestErrors.push({label,error:String(error)});return null;}
      finally{clearTimeout(watchdog);}
    }
    if(diagnostic.lifecycleObservation){
      diagnostic.lifecycle=await readAvailable('native lifecycle',()=>app.page.evaluate(()=>globalThis.__schoolNativeLifecycle));
      if(!diagnostic.lifecycle||!Array.isArray(diagnostic.lifecycle.events)){
        if(!diagnostic.harvestErrors.some(value=>value.label==='native lifecycle'))
          diagnostic.harvestErrors.push({label:'native lifecycle',error:'Passive lifecycle state is unavailable'});
      }
    }else if(diagnostic.sourceObservation){
      const observed=await readAvailable('native observation',()=>app.page.evaluate(()=>globalThis.__schoolDefaultFrames));
      if(observed&&Array.isArray(observed.frames)&&Array.isArray(observed.events)){
        const {frames,...trace}=observed;diagnostic.observation={...trace,frames:[]};
        for(const {png,...frame} of frames){
          frame.image=null;
          if(typeof png==='string'&&png.startsWith('data:image/png;base64,')){
            try{frame.image=await saveNativePng(app.state.name+'-'+frame.id+'-native',png);}
            catch(error){diagnostic.harvestErrors.push({label:'native PNG '+frame.id,error:String(error)});}
          }
          diagnostic.observation.frames.push(frame);
        }
      }else{
        diagnostic.observation=null;
        if(!diagnostic.harvestErrors.some(value=>value.label==='native observation'))
          diagnostic.harvestErrors.push({label:'native observation',error:'Observer state is unavailable'});
      }
    }
    diagnostic.final=await readAvailable('display state',()=>defaultFrameState(app));
    if(app.nativeTimers){
      diagnostic.elapsedMs=Math.round(performance.now()-app.nativeStartedAt);
      diagnostic.runTimes=app.state.run?{issued_at:app.state.run.issued_at,expires_at:app.state.run.expires_at}:null;
    }
    await writeFile(path.join(artifacts,'player-school-'+app.state.name+'.json'),JSON.stringify(diagnostic,null,2)+'\n');
    if(diagnostic.harvestErrors.length)
      throw new Error('Default-context diagnostic evidence is incomplete: '+diagnostic.harvestErrors.map(value=>value.label).join(', '));
    return diagnostic;
  }
  async function withDefaultFrameDiagnostic(app,exercise){
    let failed=false;
    try{await exercise();}
    catch(error){
      failed=true;app.state.defaultFrameDiagnostic.executionFailure={phase:app.state.phase,error:String(error)};
      throw error;
    }finally{
      try{await saveDefaultFrameDiagnostic(app);}
      catch(error){
        app.state.defaultFrameDiagnostic.persistenceFailure=String(error);
        // A failed screenshot/camera step remains the primary failure, even
        // when the page has closed or the bounded evidence read also fails.
        if(!failed)throw error;
      }
    }
  }
  function assertDefaultFrameIdle(diagnostic,observed){
    const state=diagnostic.final;
    assert.equal(state.renderer,'ready');assert.equal(state.camera,'player');
    assert.equal(state.tick,0);assert.equal(state.starts,1);assert.equal(state.submissions,0);
    assert.equal(state.sourceObserver,observed);assert.equal(state.viewport.dpr,1);
    assert.ok(state.canvas?.bufferWidth>0&&state.canvas?.bufferHeight>0);
    assert.equal(state.canvas.contextLost,false);assert.equal(state.canvas.preserveDrawingBuffer,false);
    for(const capture of diagnostic.captures)if(capture.state){
      assert.equal(capture.state.camera,capture.mode);assert.equal(capture.state.tick,0);
      assert.equal(capture.state.runId,state.runId);assert.equal(capture.state.sourceObserver,observed);
      assert.equal(capture.state.canvas?.preserveDrawingBuffer,false);
    }
  }

  const diagnosticDesktop=viewports.find(viewport=>viewport.name==='desktop');
  for(const resumed of [false,true])await runCase('desktop-default-frame-'+(resumed?'resumed-clock':'frozen')+'-viewport',
    diagnosticDesktop,{fullscreenDenied:true},async app=>{
      const diagnostic=app.state.defaultFrameDiagnostic={diagnosticOnly:true,sourceObservation:false,
        clock:resumed?'resumed-playwright-fixture-clock':'frozen-fixture-clock',
        captureOrder:'viewport-first; no oversized scene capture',captures:[],frameWaits:[]};
      await withDefaultFrameDiagnostic(app,async()=>{
        await prepareDefaultCameraCapture(app,app.state.name);
        if(resumed){
          // resume() keeps Playwright's installed timer shim. This is explicitly
          // a running fixture-clock comparison, not unmodified native timers.
          await app.page.clock.resume();
          diagnostic.frameWaits.push({mode:'follow',...await waitForResumedFixtureFrames(app)});
        }
        await defaultViewportCapture(app,'follow');
        if(resumed){
          await clickSchoolControl(app,app.page.getByTestId('football-iq-camera-player'));
          diagnostic.frameWaits.push({mode:'player',...await waitForResumedFixtureFrames(app)});
        }else await camera(app,'player');
        await defaultViewportCapture(app,'player');
      });
      assertDefaultFrameIdle(diagnostic,false);
      for(const wait of diagnostic.frameWaits){assert.equal(wait.timedOut,false);assert.equal(wait.frames,2);}
    });

  await runCase('desktop-default-frame-observed',diagnosticDesktop,
    {fullscreenDenied:true,observeDefaultFrames:true},async app=>{
      const diagnostic=app.state.defaultFrameDiagnostic={diagnosticOnly:true,sourceObservation:true,
        clock:'frozen-fixture-clock',captureOrder:'Follow element, Player element, Player viewport',captures:[]};
      await withDefaultFrameDiagnostic(app,async()=>{
        await prepareDefaultCameraCapture(app,app.state.name,()=>markDefaultFrameProbe(app,'await-follow','follow'));
        await markDefaultFrameProbe(app,'follow-element');
        diagnostic.captures.push({kind:'element',mode:'follow',image:await capture(app,app.state.name+'-follow-element',pitch(app))});
        await markDefaultFrameProbe(app,'await-player','player');
        await camera(app,'player');
        await markDefaultFrameProbe(app,'player-element');
        diagnostic.captures.push({kind:'element',mode:'player',image:await capture(app,app.state.name+'-player-element',pitch(app))});
        await markDefaultFrameProbe(app,'player-viewport');
        await defaultViewportCapture(app,'player');
        await markDefaultFrameProbe(app,'captured');
      });
      // The finally boundary persisted available PNGs/trace even if a camera
      // or capture failed. Only a complete harvest reaches these assertions.
      const {frames,...trace}=diagnostic.observation;
      assertDefaultFrameIdle(diagnostic,true);
      assert.equal(trace.errorCount,0);assert.deepEqual(trace.errors,[]);assert.deepEqual(trace.missed,[]);
      assert.equal(trace.arm,null);assert.equal(trace.trimmed,0);
      assert.ok(trace.events.some(event=>event.kind==='resize'),'Native resize calls were observed');
      assert.deepEqual(frames.map(frame=>frame.id),['follow','player']);
      for(const frame of frames){
        assert.equal(frame.mode,frame.id);assert.equal(frame.tick,0);assert.ok(frame.calls>0);
        assert.equal(frame.contextLost,false);assert.equal(frame.preserveDrawingBuffer,false);
        assert.equal(frame.boundFramebuffer,false);assert.equal(frame.pixels.length,25);
        assert.equal(frame.width,frame.canvasWidth);assert.equal(frame.height,frame.canvasHeight);
        assert.ok(diagnostic.observation.frames.find(value=>value.id===frame.id)?.image);
      }
    });

  async function nativeHostRead(label,read,deadlineMs=10_000){
    let watchdog;
    try{
      return await Promise.race([read(),new Promise((resolve,reject)=>{
        watchdog=setTimeout(()=>reject(new Error(label+' exceeded the '+deadlineMs/1000+'s host deadline')),deadlineMs);
      })]);
    }finally{clearTimeout(watchdog);}
  }
  async function waitForNativeLayout(app,label){
    const started=performance.now();let result;
    try{
      result=await nativeHostRead('native layout '+label,()=>app.page.evaluate(()=>new Promise(resolve=>{
        const start=performance.now(),samples=[];let frames=0,stable=0,previous='',request=0,done=false,last=null;
        let previousCallbackEntry=null,maxReadDurationMs=0,maxCallbackGapMs=0;
        const finish=(ready,reason)=>{
          if(done)return;done=true;clearTimeout(timer);cancelAnimationFrame(request);
          resolve({ready,reason,frames,stableFrames:stable,elapsedMs:performance.now()-start,last,samples,
            maxReadDurationMs,maxCallbackGapMs});
        };
        const timer=setTimeout(()=>finish(false,'browser-deadline'),15_000);
        const next=()=>{
          const callbackEnteredAt=performance.now();
          const callbackGapMs=previousCallbackEntry===null?null:callbackEnteredAt-previousCallbackEntry;
          previousCallbackEntry=callbackEnteredAt;
          if(callbackGapMs!==null)maxCallbackGapMs=Math.max(maxCallbackGapMs,callbackGapMs);
          frames++;
          last={frame:frames,callbackEnteredAt,callbackGapMs};
          if(samples.length===16)samples.shift();samples.push(last);
          const readStartedAt=performance.now();let ready=false,reason=null;
          try{
            const canvas=document.querySelector('[data-testid="football-iq-canvas"]');
            const rect=canvas?.getBoundingClientRect(),gl=canvas?.getContext('webgl2');
            const dimensions={x:rect?.x,y:rect?.y,width:rect?.width,height:rect?.height,
              canvasWidth:canvas?.width,canvasHeight:canvas?.height,
              bufferWidth:gl?.drawingBufferWidth,bufferHeight:gl?.drawingBufferHeight,dpr:devicePixelRatio,
              contextLost:gl?.isContextLost()??true,preserveDrawingBuffer:gl?.getContextAttributes()?.preserveDrawingBuffer??null,
              clockShimPresent:typeof globalThis.__pwClock!=='undefined',dateIsFake:Date.isFake===true};
            const time=performance.now();Object.assign(last,{time,...dimensions,readDurationMs:time-readStartedAt});
            const valid=last.width>0&&last.height>0&&last.bufferWidth>0&&last.bufferHeight>0&&
              last.canvasWidth===last.bufferWidth&&last.canvasHeight===last.bufferHeight&&!last.contextLost&&
              last.preserveDrawingBuffer===false&&!last.clockShimPresent&&!last.dateIsFake;
            // Timing is evidence, never part of the dimension-stability key.
            const key=JSON.stringify(dimensions);
            stable=valid?(key===previous?stable+1:1):0;previous=key;
            if(stable>=3){ready=true;reason='stable-dimensions';}
            else if(frames>=120)reason='frame-budget';
          }catch(error){last.readDurationMs=performance.now()-readStartedAt;reason=String(error);}
          last.callbackCompletedAt=performance.now();
          maxReadDurationMs=Math.max(maxReadDurationMs,last.readDurationMs);
          if(reason!==null){finish(ready,reason);return;}
          try{request=requestAnimationFrame(next);}catch(error){finish(false,String(error));}
        };
        request=requestAnimationFrame(next);
      })),20_000);
    }catch(error){result={ready:false,reason:String(error),hostTimeout:true};}
    app.state.defaultFrameDiagnostic.layoutWaits.push({label,...result,hostElapsedMs:Math.round(performance.now()-started)});
    assert.equal(result.ready,true,'Native dimensions must settle without requesting a product draw: '+JSON.stringify(result));
  }
  async function nativeCaptureBoundary(app,kind,mode,failed=false){
    await nativeHostRead('native capture boundary',()=>app.page.evaluate(({kind,mode,failed})=>{
      const probe=globalThis.__schoolNativeLifecycle;if(!probe)return;
      try{
        probe.phase=mode+'-'+kind;
        const canvas=document.querySelector('[data-testid="football-iq-canvas"]');
        const shell=document.querySelector('[data-testid="football-iq-scene"]');
        const pitch=document.querySelector('[data-testid="football-iq-pitch"]');
        if(probe.events.length===512){probe.events.shift();probe.trimmed++;}
        probe.events.push({kind,sequence:++probe.sequence,phase:probe.phase,time:performance.now(),mode,failed,
          actualCamera:shell?.dataset.camera,tick:Number(pitch?.dataset.tick),canvasWidth:canvas?.width,canvasHeight:canvas?.height});
      }catch(error){
        try{probe.errorCount++;if(probe.errors.length<8)probe.errors.push(String(error));}catch{}
      }
    },{kind,mode,failed}));
  }
  async function nativeViewportCapture(app,mode){
    let failed=false;
    try{
      await nativeCaptureBoundary(app,'capture-start',mode);
      const image=await capture(app,app.state.name+'-'+mode+'-viewport',undefined,app.screenshotAnimations);
      const row={kind:'viewport',mode,image};app.state.defaultFrameDiagnostic.captures.push(row);
      row.state=await nativeHostRead('native captured state',()=>defaultFrameState(app));
    }catch(error){failed=true;throw error;}
    finally{
      try{await nativeCaptureBoundary(app,'capture-end',mode,failed);}
      catch(error){
        app.state.defaultFrameDiagnostic.boundaryErrors.push(String(error));
        if(!failed)throw error;
      }
    }
  }
  function assertNativeCssCorrespondence(diagnostic){
    // Shared setup already restored Auto. Validate only settled non-quality
    // evidence after harvest; transient samples never change capture timing.
    const sizes=diagnostic.layoutWaits.filter(wait=>wait.ready&&!wait.label.startsWith('quality-'))
      .map(wait=>({label:'layout '+wait.label,...wait.last}));
    for(const [label,state] of [['final',diagnostic.final],...diagnostic.captures.map(capture=>[capture.mode+' capture',capture.state])]){
      sizes.push({label,width:state.canvas?.width,height:state.canvas?.height,dpr:state.viewport.dpr,
        canvasWidth:state.canvas?.pixelWidth,canvasHeight:state.canvas?.pixelHeight,
        bufferWidth:state.canvas?.bufferWidth,bufferHeight:state.canvas?.bufferHeight});
    }
    for(const size of sizes){
      assert.equal(size.dpr,1,size.label+' must retain the restored DPR');
      assert.ok(size.width>0&&size.height>0&&size.width*size.height<=1600000,
        size.label+' must remain within the known Auto pixel budget at DPR 1');
      for(const [axis,css,canvas,buffer] of [['width',size.width,size.canvasWidth,size.bufferWidth],
        ['height',size.height,size.canvasHeight,size.bufferHeight]]){
        const expected=Math.round(css);
        assert.ok(Math.abs(canvas-expected)<=1,size.label+' canvas '+axis+' must correspond to rounded CSS within one pixel');
        assert.ok(Math.abs(buffer-expected)<=1,size.label+' WebGL '+axis+' must correspond to rounded CSS within one pixel');
      }
    }
  }
  const nativeCases=[
    {name:'desktop-native-e-unobserved-allow',observed:false,animations:'allow'},
    {name:'desktop-native-f-passive-allow',observed:true,animations:'allow'},
    {name:'desktop-native-g-passive-disabled',observed:true,animations:'disabled'}
  ];
  const nativeStart=performance.now(),nativeDurations=[];
  for(const sample of nativeCases){
    const started=performance.now();
    await runCase(sample.name,diagnosticDesktop,{fullscreenDenied:true,nativeTimers:true,
      observeNativeLifecycle:sample.observed,screenshotAnimations:sample.animations,nativeStartedAt:started},async app=>{
      const diagnostic=app.state.defaultFrameDiagnostic={diagnosticOnly:true,sourceObservation:sample.observed,
        lifecycleObservation:sample.observed,clock:'native-browser-timers',animations:sample.animations,
        clockAnchor:app.state.nativeTiming,practice_at:'2026-12-14T08:00:00Z',runLifetimeMs:601000,
        captureOrder:'Follow viewport first, then Player viewport',captures:[],layoutWaits:[],boundaryErrors:[]};
      await withDefaultFrameDiagnostic(app,async()=>{
        const anchor=app.state.nativeTiming;
        assert.ok(!anchor?.anchorError,'The real browser timestamp must be recorded: '+anchor?.anchorError);
        assert.ok(Number.isFinite(anchor?.browserEpochMs));
        assert.equal(anchor.clockShimPresent,false);assert.equal(anchor.dateIsFake,false);
        assert.ok(anchor.browserEpochMs>=Date.parse(diagnostic.practice_at),'The unchanged practice date must already be available');
        const settle=label=>waitForNativeLayout(app,label);
        await prepareDefaultCameraCapture(app,app.state.name,undefined,settle);
        await nativeViewportCapture(app,'follow');
        await camera(app,'player',settle);
        await nativeViewportCapture(app,'player');
      });
      assertDefaultFrameIdle(diagnostic,sample.observed);
      assertNativeCssCorrespondence(diagnostic);
      assert.deepEqual(diagnostic.boundaryErrors,[]);
      for(const state of [diagnostic.final,...diagnostic.captures.map(capture=>capture.state)]){
        assert.equal(state.clockShimPresent,false);assert.equal(state.dateIsFake,false);
        assert.equal(state.bufferReadObserver,false);assert.equal(state.lifecycleObserver,sample.observed);
        assert.ok(Number.isFinite(state.browserEpochMs)&&state.browserEpochMs<Date.parse(app.state.run.expires_at),
          'A native capture or final state reached the unchanged run expiry');
      }
      assert.equal(Date.parse(app.state.run.issued_at),diagnostic.clockAnchor.browserEpochMs-1000);
      assert.equal(Date.parse(app.state.run.expires_at),diagnostic.clockAnchor.browserEpochMs+600000);
      assert.equal(Date.parse(app.state.run.expires_at)-Date.parse(app.state.run.issued_at),diagnostic.runLifetimeMs);
      assert.deepEqual(app.state.run.definition,app.scenario);assert.equal(app.state.run.fingerprint,'a'.repeat(64));
      if(sample.observed){
        const trace=diagnostic.lifecycle;
        assert.equal(trace.errorCount,0);assert.deepEqual(trace.errors,[]);assert.equal(trace.trimmed,0);
        for(const kind of ['resize-enter','resize-exit','loop-request'])assert.ok(trace.events.some(event=>event.kind===kind));
        assert.deepEqual(trace.events.filter(event=>event.kind.startsWith('capture-')).map(event=>[event.kind,event.mode]),
          [['capture-start','follow'],['capture-end','follow'],['capture-start','player'],['capture-end','player']]);
      }
    });
    nativeDurations.push({name:sample.name,elapsedMs:Math.round(performance.now()-started)});
  }
  report.nativeFrameDiagnosticDuration={elapsedMs:Math.round(performance.now()-nativeStart),cases:nativeDurations};
  await writeFile(path.join(artifacts,'player-school-3d-report.json'),JSON.stringify(report,null,2)+'\n');

  for(const viewport of viewports)await runCase(viewport.name+'-held-controls',viewport,
    {definition:controlsDefinition,fullscreenDenied:true},async app=>{
      assert.equal(await openGame(app),'ready');
      await app.page.getByTestId('football-iq-fullscreen').click();await advance(app,16);
      await controlsGeometry(app);await capture(app,viewport.name+'-broadcast-controls',pitch(app));
      const field=app.page.getByTestId('football-iq-field'),segments=[];
      const remember=async(label,start,mode='broadcast',yaw=0)=>{
        const box=await app.page.getByTestId('football-iq-canvas').boundingBox();assert.ok(box);
        segments.push({label,start,end:await tick(app),mode,yaw,aspect:box.width/box.height});
        app.state.controlSegments=segments;
      };
      const noResidual=async(label)=>{
        const stopped=await tick(app);await advance(app,300);await expectTick(app,stopped,label);
        assert.equal(await pitch(app).getAttribute('data-held'),'none');
      };
      phase(app,'continuous camera-relative input and a single pass');
      const start=await tick(app);
      if(viewport.touch){
        // CDP drives real touch contacts, including a non-primary second finger.
        await app.page.evaluate(()=>{
          window.__schoolPassPointers=[];
          document.addEventListener('pointerdown',event=>{
            if(event.target instanceof Element&&event.target.closest('[data-testid="football-iq-pass"]'))
              window.__schoolPassPointers.push({primary:event.isPrimary,type:event.pointerType});
          },true);
        });
        const held=await beginStick(app);await advance(app,300);await remember('initial steer',start);
        const target=Number(await app.page.getByTestId('football-iq-selected-target').getAttribute('data-target'));
        assert.ok(target!==1&&app.scenario.actors.some(actor=>actor.id===target&&actor.attacker));
        const pass=await app.page.getByTestId('football-iq-pass').boundingBox();assert.ok(pass);
        const second={id:2,x:pass.x+pass.width/2,y:pass.y+pass.height/2,radiusX:5,radiusY:5,force:1};
        await touch(app,'touchStart',[held,second]);
        // An active-point update releases only the second contact; touchEnd
        // would release the thumbstick as well.
        await touch(app,'touchMove',[held]);
        assert.deepEqual(await app.page.evaluate(()=>window.__schoolPassPointers),[{primary:false,type:'touch'}]);
        assert.equal(await pitch(app).getAttribute('data-held'),'stick','Passing retains the physically held stick');
        await advance(app,1000);await endStick(app);
        app.expectedReceiver=target;
      }else{
        await field.focus();await app.page.keyboard.down('d');await advance(app,300);await remember('initial steer',start);
        app.expectedReceiver=Number(await app.page.getByTestId('football-iq-selected-target').getAttribute('data-target'));
        await app.page.keyboard.press('Space');await advance(app,1000);await app.page.keyboard.up('d');
      }
      const receptionEnd=await tick(app);await noResidual('Releasing live input stops movement after reception');

      phase(app,'camera and focus cancellation');
      await field.focus();await app.page.keyboard.down('d');await advance(app,100);
      await camera(app,'follow');await noResidual('Changing camera clears a key that is still physically held');
      await app.page.keyboard.up('d');
      let mark=await tick(app);await field.focus();await app.page.keyboard.down('d');await advance(app,300);await app.page.keyboard.up('d');
      await remember('follow steer',mark,'follow');await noResidual('Key release has no residual input');
      const canvas=await app.page.getByTestId('football-iq-canvas').boundingBox();assert.ok(canvas);
      const from={x:canvas.x+canvas.width*.22,y:canvas.y+canvas.height*.36};
      const dx=Math.max(200,canvas.width)*.3125;
      await app.page.mouse.move(from.x,from.y);await app.page.mouse.down();
      await app.page.mouse.move(from.x+dx,from.y,{steps:5});await app.page.mouse.up();await advance(app,100);
      mark=await tick(app);await field.focus();await app.page.keyboard.down('d');await advance(app,300);await app.page.keyboard.up('d');
      await remember('orbited follow steer',mark,'follow',-Math.PI/2);
      await noResidual('Orbit-relative held movement releases cleanly');
      await field.focus();await app.page.keyboard.down('w');await advance(app,100);
      await app.page.keyboard.down('s');
      const opposed=await tick(app);await advance(app,300);await expectTick(app,opposed,'Opposing physical keys stop steering');
      await app.page.keyboard.up('s');await advance(app,200);
      assert.ok(await tick(app)>opposed,'Releasing one opposing key resumes the key still physically held');
      await app.page.keyboard.up('w');await noResidual('Releasing the remaining key stops steering');
      await field.focus();await app.page.keyboard.down('w');await app.page.keyboard.down('ArrowUp');await advance(app,100);
      await app.page.keyboard.up('w');const alias=await tick(app);await advance(app,200);
      assert.ok(await tick(app)>alias,'Releasing W does not discard an independently held ArrowUp');
      await app.page.keyboard.up('ArrowUp');await noResidual('Both physical aliases must be released to stop');
      await field.focus();await app.page.keyboard.down('a');await advance(app,100);
      await app.page.keyboard.press('Tab');
      if(viewport.touch){
        await app.page.keyboard.press('Tab');
        assert.equal(await app.page.getByTestId('football-iq-target-next').evaluate(node=>document.activeElement===node),true,'Touch HUD retains native focus navigation');
      }else{
        assert.equal(await app.page.getByTestId('football-iq-assisted-controls').locator('summary').evaluate(node=>document.activeElement===node),true,'Desktop Tab reaches optional assistance without hidden touch controls');
      }
      await noResidual('Native Tab outside the field/stick releases input while its key is still held');
      await app.page.keyboard.up('a');
      await field.focus();await app.page.keyboard.down('d');await advance(app,100);
      await clickSchoolControl(app,app.page.getByTestId('football-iq-toggle-pause'));
      await noResidual('Pause clears held steering');
      await camera(app,'player');await camera(app,'broadcast');
      assert.equal(await pitch(app).getAttribute('data-paused'),'true','Camera inspection cannot resume a paused run');
      await noResidual('Paused camera choices never append a command');
      await clickSchoolControl(app,app.page.getByTestId('football-iq-toggle-pause'));await noResidual('Resume cannot restore a held key');
      await app.page.keyboard.up('d');

      if(viewport.touch){
        phase(app,'touch cancellation and landscape');
        await beginStick(app);await advance(app,100);await touch(app,'touchCancel',[]);
        await noResidual('Browser touchcancel clears the captured stick');
        await beginStick(app);await advance(app,100);
        await app.page.setViewportSize({width:844,height:390});app.viewport={...viewport,width:844,height:390};
        await noResidual('Orientation resize clears a stick that is still physically held');await endStick(app);
        await camera(app,'broadcast');await controlsGeometry(app);
        await capture(app,'landscape-broadcast-controls',pitch(app));
      }

      if(!viewport.touch){
        await app.page.setViewportSize({width:390,height:844});await advance(app,16);
        assert.equal(await pitch(app).getAttribute('data-input-mode'),'keyboard-mouse','A narrow mouse-driven window is not a touch device');
        assert.equal(await app.page.getByTestId('football-iq-stick').count(),0);
        await app.page.setViewportSize({width:viewport.width,height:viewport.height});await advance(app,16);
      }
      phase(app,'canonical command and reception proof');
      // Finish with deliberate alternating held inputs, then inspect only the
      // real API submission. No test reads private Svelte state or fake grade.
      await camera(app,'tactical');
      for(let i=0;i<30&&await tick(app)<app.scenario.tick_limit;i++){
        await field.focus();const key=i%2?'a':'d';await app.page.keyboard.down(key);
        await advance(app,400);await app.page.keyboard.up(key);await advance(app,100);
      }
      await expectTick(app,app.scenario.tick_limit,'The actual controller reaches its authorized limit');
      assert.equal(app.state.submissions.length,0,'Held controls never submit automatically');
      // Keep native input and all replay/submission assertions. The frozen
      // desktop fixture can leave the result control partly below its scroll
      // viewport after the tactical camera/resize sequence; ordinary
      // Playwright actionability has timed out here twice on unchanged code.
      await clickSchoolControl(app,app.page.getByRole('button',{name:'Επιβεβαίωση αποτελέσματος',exact:true}),'heldConfirmationHit');
      await app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}).waitFor();
      assert.equal(app.state.submissions.length,1);
      const submitted=app.state.submissions[0].commands,replay=replayPassing(app.scenario,submitted);
      const passes=submitted.filter(command=>command.action==='pass');
      assert.deepEqual(passes.map(command=>command.target),[app.expectedReceiver],'One intentional activation produces exactly one pass');
      const passTick=passes[0].tick;
      const reception=replay.frames.find(frame=>frame.tick>passTick&&frame.carrier===app.expectedReceiver);
      assert.ok(reception&&reception.tick<receptionEnd,'Pass reaches the selected teammate while the same input is held');
      const receiverAtCatch=reception.actors.find(actor=>actor.id===app.expectedReceiver).position;
      const afterHeld=replay.frames[receptionEnd].actors.find(actor=>actor.id===app.expectedReceiver).position;
      assert.notDeepEqual(afterHeld,receiverAtCatch,'Continuing physical input steers the new carrier');
      const firstAtPass=replay.frames[passTick].actors.find(actor=>actor.id===1).position;
      assert.deepEqual(replay.frames[receptionEnd].actors.find(actor=>actor.id===1).position,firstAtPass,'The former carrier cannot retain movement ownership');
      for(const frame of replay.frames.filter(frame=>frame.tick>=passTick&&frame.tick<reception.tick)){
        if(frame.carrier===null)assert.equal(submitted[frame.tick].action,'wait','Only canonical waits occur during flight');
      }
      for(const segment of segments){
        const moves=submitted.slice(segment.start,segment.end).filter(command=>command.action==='move');
        assert.ok(moves.length>=2,segment.label+' advances without operating-system key-repeat');
        const sum=moves.reduce((p,c)=>({x:p.x+c.x,y:p.y+c.y}),{x:0,y:0});
        const pose=footballCameraPose(segment.mode,app.scenario,{x:1600,y:2000},segment.aspect,segment.yaw);
        const fx=pose.target.x-pose.position.x,fy=pose.target.z-pose.position.z,length=Math.hypot(fx,fy);
        const right={x:-fy/length,y:fx/length};
        assert.ok(sum.x*right.x+sum.y*right.y>moves.length*.6,segment.label+' follows the visible camera right direction');
      }
      assert.equal(app.state.starts,1);assert.equal(replay.finished,true);
    });

  await runCase('tablet-touch-controls',{name:'tablet',width:1024,height:768,touch:true},
    {definition:controlsDefinition,fullscreenDenied:true,observeBrand:true},async app=>{
      assert.equal(await openGame(app),'ready');
      await app.page.getByTestId('football-iq-fullscreen').click();await advance(app,16);
      await controlsGeometry(app);
      await beginStick(app);await advance(app,300);
      assert.ok(await tick(app)>0,'A wide tablet retains continuous touchscreen steering');
      await endStick(app);const stopped=await tick(app);await advance(app,300);
      await expectTick(app,stopped,'Tablet touch release stops steering');
      app.state.clubBrand=await assertFootballClubBrand(app.page);
      const canvas=await canvasHandle(app);
      await captureNativeCanvas('tablet-greek-club-pitch',canvas);
      app.state.stadiumLed=await assertStadiumLedGeometry(app.page,app.scenario.width,app.scenario.height);
      await app.page.setViewportSize({width:768,height:1024});app.viewport={...app.viewport,width:768,height:1024};
      await advance(app,16);await controlsGeometry(app);
      assert.equal(app.state.starts,1);assert.equal(app.state.submissions.length,0);
    });

  const blocked=structuredClone(definition);blocked.actors.find(actor=>actor.id===3).start={x:750,y:850};
  await runCase('phone-blocked-movement',viewports[0],{definition:blocked},async app=>{
    assert.equal(await openGame(app),'ready');await camera(app,'tactical');
    await startMovement(app,{x:950,y:850});await advance(app,1500);
    await expectTick(app,5,'Blocked cardinal movement stops on its first unchanged position');
    assert.equal(await pitch(app).getAttribute('data-moving'),'false');
    await advance(app,1000);await expectTick(app,5);assert.equal(app.state.submissions.length,0);
  });

  await runCase('phone-context-loss',viewports[0],{},async app=>{
    assert.equal(await openGame(app),'ready');
    const handle=await canvasHandle(app);
    const lost=await handle.evaluate(canvas=>{const extension=canvas.getContext('webgl2')?.getExtension('WEBGL_lose_context');extension?.loseContext();return !!extension;});
    assert.equal(lost,true,'Browser exposes real WebGL context loss');
    await app.page.waitForFunction(()=>document.querySelector('[data-testid="football-iq-scene"]')?.getAttribute('data-renderer')==='fallback');
    await expectTick(app,0);assert.equal(app.state.starts,1);
    assert.equal(await scene(app).getAttribute('data-camera'),'tactical','Fallback announces the camera actually shown');
    assert.equal(await app.page.getByTestId('football-iq-assisted-controls').getAttribute('open'),'');
    const svg=app.page.getByTestId('football-iq-field').getByRole('img',{name:'Θέσεις παικτών και μπάλας',exact:true});await svg.scrollIntoViewIfNeeded();
    const destination=await svg.evaluate(node=>{const point=new DOMPoint(600,850).matrixTransform(node.getScreenCTM());return {x:point.x,y:point.y};});
    await app.page.touchscreen.tap(destination.x,destination.y);await advance(app,500);
    await expectTick(app,3,'Fallback touch input continues the same run');assert.equal(app.state.starts,1);
    await capture(app,'phone-context-loss-fallback',pitch(app));
  });

  await runCase('phone-import-fallback',viewports[0],{blockImport:true,delayImport:true},async app=>{
    const opened=openGame(app),field=app.page.getByTestId('football-iq-field');
    await field.waitFor();assert.equal(await scene(app).getAttribute('data-renderer'),'loading');
    await field.focus();await app.page.keyboard.down('d');await app.page.keyboard.press('Space');await advance(app,300);await app.page.keyboard.up('d');
    await expectTick(app,0,'Loading cannot steer with an unavailable camera basis');
    app.releaseImport();assert.equal(await opened,'fallback');assert.equal(app.state.blockedImports,1);assert.equal(app.state.starts,1);
    await app.page.getByRole('button',{name:'Δεξιά',exact:true}).click();await expectTick(app,1);
    await advance(app,500);await expectTick(app,1,'Import fallback has no automatic countdown');
  });

  for(const viewport of [viewports[1],{name:'short-desktop',width:1024,height:600,touch:false}]){
    const keyboardPause=viewport.name==='short-desktop';
    await runCase(viewport.name+'-2d-fallback-'+(keyboardPause?'keyboard':'mouse'),viewport,{blockImport:true},async app=>{
      phase(app,'native desktop controls on the 2D pitch');
      assert.equal(await openGame(app),'fallback');assert.equal(app.state.blockedImports,1);
      const field=app.page.getByTestId('football-iq-field'),pause=app.page.getByTestId('football-iq-toggle-pause');
      const svg=field.getByRole('img',{name:'Θέσεις παικτών και μπάλας',exact:true});
      const assist=app.page.getByTestId('football-iq-assisted-controls');
      assert.equal(await pitch(app).getAttribute('data-input-mode'),'keyboard-mouse');
      assert.equal(await assist.getAttribute('open'),null,'Desktop fallback does not open assistance automatically');
      for(const id of ['football-iq-stick','football-iq-pass','football-iq-target-next']){
        assert.equal(await app.page.getByTestId(id).count(),0,id+' must stay absent in the desktop fallback');
      }
      const locateGround=()=>svg.evaluate(node=>{
        const point=new DOMPoint(600,850).matrixTransform(node.getScreenCTM());
        return {x:point.x,y:point.y,hit:node.contains(document.elementFromPoint(point.x,point.y))};
      });
      let ground=await locateGround();
      if(!ground.hit&&ground.y>=viewport.height){
        await app.page.mouse.move(viewport.width/2,viewport.height/2);
        await app.page.mouse.wheel(0,Math.ceil(ground.y-viewport.height*.75));
        await app.page.waitForFunction(()=>{
          const node=document.querySelector('[aria-label="Θέσεις παικτών και μπάλας"]');
          const point=new DOMPoint(600,850).matrixTransform(node.getScreenCTM());
          return node.contains(document.elementFromPoint(point.x,point.y));
        });
        ground=await locateGround();
      }
      assert.equal(ground.hit,true,'Native pointer reaches the SVG without recentering a control');
      await app.page.mouse.click(ground.x,ground.y);await advance(app,500);
      await expectTick(app,3,'SVG click moves to the selected ground point');
      assert.equal(await field.evaluate(node=>document.activeElement===node),true);
      await app.page.keyboard.down('d');await advance(app,100);
      assert.equal(await pitch(app).getAttribute('data-held'),'keyboard');
      assert.ok(await tick(app)>3,'Holding D steers before pause');

      phase(app,'pause without programmatic recentering');
      if(keyboardPause){
        for(let i=0;i<8;i++){
          if(await pause.evaluate(node=>document.activeElement===node))break;
          await app.page.keyboard.press('Shift+Tab');
        }
        assert.equal(await pause.evaluate(node=>document.activeElement===node),true,'Native Shift+Tab reaches Pause');
        await app.page.keyboard.press('Enter');
      }else{
        const hit=await pause.evaluate(node=>{
          const rect=node.getBoundingClientRect(),x=rect.left+rect.width/2,y=rect.top+rect.height/2;
          return {x,y,reachable:node.contains(document.elementFromPoint(x,y))};
        });
        assert.ok(hit.reachable,'Pause must receive the native pointer without test recentering');
        await app.page.mouse.click(hit.x,hit.y);
      }
      const stopped=await tick(app);
      assert.equal(await pitch(app).getAttribute('data-paused'),'true');
      assert.equal(await pitch(app).getAttribute('data-held'),'none');
      await advance(app,500);await expectTick(app,stopped,'No commands while paused and D remains physically held');
      if(keyboardPause)await app.page.keyboard.press('Enter');
      else{
        const box=await pause.boundingBox();assert.ok(box);
        await app.page.mouse.click(box.x+box.width/2,box.y+box.height/2);
      }
      assert.equal(await pitch(app).getAttribute('data-paused'),'false');
      await advance(app,500);await expectTick(app,stopped,'Resume does not replay a held key or an old destination');
      await app.page.keyboard.up('d');

      phase(app,'deliberate keyboard pass and same-run receipt');
      await field.focus();
      const selected=app.page.getByTestId('football-iq-selected-target'),target=4;
      for(let i=0;i<3;i++){
        await app.page.keyboard.press('e');
        if(await selected.getAttribute('data-target')===String(target))break;
      }
      assert.equal(await selected.getAttribute('data-target'),String(target),'E selects the known open teammate');
      await app.page.keyboard.press('Space');await expectTick(app,stopped+1,'Space issues one pass');
      await advance(app,1000);
      assert.equal(await pitch(app).getAttribute('data-moving'),'false');
      const afterFlight=await tick(app);
      await advance(app,500);await expectTick(app,afterFlight,'Only ball flight can add automatic waits');
      if(afterFlight<app.scenario.tick_limit){
        await clickSchoolControl(app,assist.locator('summary'));
        for(let expected=afterFlight+1;expected<=app.scenario.tick_limit;expected++){
          await clickSchoolControl(app,app.page.getByRole('button',{name:'Αναμονή',exact:true}));
          await expectTick(app,expected);await advance(app,100);
        }
      }
      assert.equal(app.state.submissions.length,0);
      await clickSchoolControl(app,app.page.getByRole('button',{name:'Επιβεβαίωση αποτελέσματος',exact:true}));
      await app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}).waitFor();
      assert.equal(await app.page.getByTestId('football-iq-review-open').count(),0);
      await clickSchoolControl(app,app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}));
      await app.page.getByTestId('football-iq-review-open').waitFor();
      assert.equal(app.state.starts,1);
      assert.equal(app.state.submissions.length,2);
      const [first,retry]=app.state.submissions;
      assert.deepEqual(retry,first,'Retry keeps the same run and exact command trace');
      assert.deepEqual(first.commands.slice(0,stopped),Array.from({length:stopped},(_,i)=>({tick:i+1,action:'move',x:1,y:0,target:0})));
      assert.deepEqual(first.commands[stopped],{tick:stopped+1,action:'pass',x:0,y:0,target});
      assert.ok(first.commands.slice(stopped+1).every(command=>command.action==='wait'));
      assert.deepEqual(replayPassing(app.scenario,first.commands).evidence.map(pass=>pass.outcome),['received']);
    });
  }

  for(const viewport of viewports)await runCase(viewport.name+'-2d-gesture-parity',viewport,
    {blockImport:true,definition:{...definition,tick_limit:150}},async app=>{
      phase(app,'native fallback pointer gestures');
      assert.equal(await openGame(app),'fallback');assert.equal(app.state.starts,1);
      const svg=app.page.getByTestId('football-iq-field').getByRole('img',{name:'Θέσεις παικτών και μπάλας',exact:true});
      await svg.scrollIntoViewIfNeeded();
      const at=(x,y)=>svg.evaluate((node,[x,y])=>{
        const point=new DOMPoint(x,y).matrixTransform(node.getScreenCTM());
        return {x:point.x,y:point.y,hit:node.contains(document.elementFromPoint(point.x,point.y))};
      },[x,y]);
      const [grass,dragStart,dragEnd,defender,teammate]=await Promise.all([at(600,850),at(600,1100),at(800,1100),at(1000,650),at(800,1350)]);
      assert.ok([grass,dragStart,dragEnd,defender,teammate].every(point=>point.hit),'Real pitch targets are visible and unobstructed');
      assert.ok(Math.hypot(dragEnd.x-dragStart.x,dragEnd.y-dragStart.y)>8,'Drag travels more than eight CSS pixels');
      const letterbox=await svg.evaluate(node=>{
        const b=node.getBoundingClientRect(),m=node.getScreenCTM(),v=node.viewBox.baseVal;
        const topLeft=new DOMPoint(v.x,v.y).matrixTransform(m);
        const point=b.top+4<topLeft.y?{x:(b.left+b.right)/2,y:b.top+4}:{x:b.left+4,y:(b.top+b.bottom)/2};
        const svgPoint=new DOMPoint(point.x,point.y).matrixTransform(m.inverse());
        return {...point,hit:node.contains(document.elementFromPoint(point.x,point.y)),
          outside:svgPoint.x<v.x||svgPoint.y<v.y||svgPoint.x>v.x+v.width||svgPoint.y>v.y+v.height};
      });
      assert.ok(letterbox.hit&&letterbox.outside,'Letterbox target is inside the SVG element but outside the pitch');
      const point=({x,y})=>({id:1,x,y,radiusX:4,radiusY:4,force:1});
      const click=p=>viewport.touch?app.page.touchscreen.tap(p.x,p.y):app.page.mouse.click(p.x,p.y);
      const snapshot=async()=>({
        tick:await tick(app),moving:await pitch(app).getAttribute('data-moving'),
        held:await pitch(app).getAttribute('data-held'),starts:app.state.starts,
        target:await app.page.getByTestId('football-iq-selected-target').getAttribute('data-target'),
        run:app.state.run.run_id,submissions:app.state.submissions.length
      });
      const regressions=[];
      async function reject(name,gesture){
        const before=await snapshot();
        await gesture();await advance(app,800);
        const after=await snapshot();
        if(JSON.stringify(before)!==JSON.stringify(after))regressions.push({name,before,after});
        if(after.moving==='true')await advance(app,6000);
        assert.equal(await pitch(app).getAttribute('data-moving'),'false','No prior movement can contaminate the next gesture');
      }
      await reject('defender center',()=>click(defender));
      await reject('inside SVG letterbox',()=>click(letterbox));
      if(viewport.touch){
        await reject('touch drag and return',async()=>{
          await touch(app,'touchStart',[point(dragStart)]);await touch(app,'touchMove',[point(dragEnd)]);
          await touch(app,'touchMove',[point(dragStart)]);await touch(app,'touchEnd',[]);
        });
        await reject('touchcancel',async()=>{
          await touch(app,'touchStart',[point(grass)]);await touch(app,'touchCancel',[]);
        });
      }else{
        const outside=await svg.evaluate((node,y)=>{
          const x=node.getBoundingClientRect().left-3;
          return {x,y,valid:x>0&&!node.contains(document.elementFromPoint(x,y))};
        },grass.y);
        assert.ok(outside.valid,'Mouse press begins outside the SVG');
        await reject('mouse up inside after an outside press',async()=>{
          await app.page.mouse.move(outside.x,outside.y);await app.page.mouse.down();
          await app.page.mouse.move(grass.x,grass.y);await app.page.mouse.up();
        });
        await reject('mouse drag and return',async()=>{
          await app.page.mouse.move(dragStart.x,dragStart.y);await app.page.mouse.down();
          await app.page.mouse.move(dragEnd.x,dragEnd.y);await app.page.mouse.move(dragStart.x,dragStart.y);
          await app.page.mouse.up();
        });
      }
      assert.deepEqual(regressions,[],'Rejected gestures must keep the same run, tick, target and movement');
      phase(app,'ordinary ground and teammate still work');
      await click(grass);await advance(app,500);await expectTick(app,3,'Valid ground input still moves');
      assert.equal(await pitch(app).getAttribute('data-moving'),'false');
      await click(teammate);await expectTick(app,4,'Valid teammate input still passes');
      await advance(app,500);assert.ok(await tick(app)>4,'Legal ball-flight wait completes the selected pass');
      assert.equal(app.state.starts,1);assert.equal(app.state.submissions.length,0);
    });

  await runCase('desktop-live-context-loss-held-key',viewports[1],{},async app=>{
    phase(app,'live 3D movement before losing the context');
    assert.equal(await openGame(app),'ready');
    await camera(app,'tactical');
    const field=app.page.getByTestId('football-iq-field');
    const active=()=>field.evaluate(node=>document.activeElement===node);
    const selected=app.page.getByTestId('football-iq-selected-target');
    const run=app.state.run.run_id,canvas=await canvasHandle(app);
    await field.focus();assert.equal(await active(),true);
    await app.page.keyboard.down('d');await advance(app,16);
    await expectTick(app,1,'Native D produces a first move while 3D is active');
    assert.equal(await pitch(app).getAttribute('data-held'),'keyboard');
    assert.equal(await active(),true);
    const targetBefore=await selected.getAttribute('data-target');

    phase(app,'genuine context loss with the key still down');
    const requested=await canvas.evaluate(node=>{
      const context=node.getContext('webgl2');
      const extension=context?.getExtension('WEBGL_lose_context');
      if(!context||context.isContextLost()||!extension)return false;
      extension.loseContext();return true;
    });
    assert.equal(requested,true,'A running WebGL2 context is genuinely lost');
    await app.page.waitForFunction(()=>document.querySelector('[data-testid="football-iq-scene"]')?.getAttribute('data-renderer')==='fallback');
    await disposed(canvas,app);
    assert.equal(await active(),true,'The same pitch retains focus without test repair');
    assert.equal(await pitch(app).getAttribute('data-held'),'none');
    assert.equal(await pitch(app).getAttribute('data-moving'),'false');
    assert.equal(await pitch(app).getAttribute('data-input-mode'),'keyboard-mouse');
    assert.equal(await selected.getAttribute('data-target'),targetBefore);
    await expectTick(app,1,'Fallback does not append a command during the transition');
    await advance(app,600);await expectTick(app,1,'The physically held key does not restart movement in fallback');
    assert.equal(app.state.starts,1);assert.equal(app.state.run.run_id,run);
    assert.equal(app.state.submissions.length,0);

    phase(app,'fresh input, deliberate pass and unchanged receipt retry');
    await app.page.keyboard.up('d');await advance(app,300);
    await expectTick(app,1,'Releasing the old key is not a new command');
    await app.page.keyboard.down('d');await advance(app,16);
    await expectTick(app,2,'A fresh keypress moves in the same attempt');
    await app.page.keyboard.up('d');await advance(app,200);
    await expectTick(app,2);
    for(let i=0;i<3;i++){
      await app.page.keyboard.press('e');
      if(await selected.getAttribute('data-target')==='4')break;
    }
    assert.equal(await selected.getAttribute('data-target'),'4');
    await app.page.keyboard.press('Space');await expectTick(app,3,'A new deliberate pass is the next command');
    await advance(app,700);
    const afterFlight=await tick(app);
    assert.ok(afterFlight>3,'Ball flight produces only its existing wait commands');
    await advance(app,400);await expectTick(app,afterFlight,'There is no automatic command after reception');
    const assist=app.page.getByTestId('football-iq-assisted-controls');
    assert.equal(await assist.getAttribute('open'),null,'Desktop should not automatically open assistance after context loss');
    await clickSchoolControl(app,assist.locator('summary'));
    for(let expected=afterFlight+1;expected<=app.scenario.tick_limit;expected++){
      await clickSchoolControl(app,app.page.getByRole('button',{name:'Αναμονή',exact:true}));
      await expectTick(app,expected);await advance(app,100);
    }
    assert.equal(app.state.submissions.length,0);
    await clickSchoolControl(app,app.page.getByRole('button',{name:'Επιβεβαίωση αποτελέσματος',exact:true}));
    await app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}).waitFor();
    assert.equal(await app.page.getByTestId('football-iq-review-open').count(),0);
    await clickSchoolControl(app,app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}));
    await app.page.getByTestId('football-iq-review-open').waitFor();
    assert.equal(app.state.starts,1);assert.equal(app.state.submissions.length,2);
    const [first,retry]=app.state.submissions;
    assert.equal(first.run_id,run);assert.deepEqual(retry,first);
    assert.deepEqual(first.commands,[
      {tick:1,action:'move',x:1,y:0,target:0},{tick:2,action:'move',x:1,y:0,target:0},
      {tick:3,action:'pass',x:0,y:0,target:4},
      ...Array.from({length:app.scenario.tick_limit-3},(_,i)=>({tick:i+4,action:'wait',x:0,y:0,target:0}))
    ]);
    assert.deepEqual(replayPassing(app.scenario,first.commands).evidence.map(pass=>pass.outcome),['received']);
  });

  let broadcastTrace;
  // A real, visible support player straddles the legacy and final distance
  // thresholds during the reduced-motion shot without entering the pass lane.
  const detailDefinition={...definition,actors:definition.actors.map(actor=>
    actor.id===3?{...actor,start:{x:400,y:1500}}:actor)};
  for(const [viewport,cadence] of [[viewports[1],'regular'],[viewports[1],'stall'],[viewports[1],'reduced'],
    [viewports[0],'regular'],[viewports[1],'unfit']])await runCase(viewport.name+'-broadcast-flight-'+cadence,viewport,
    {definition:detailDefinition,observeBroadcast:true,observeBrand:cadence==='regular',reducedMotion:cadence==='reduced'?'reduce':'no-preference'},async app=>{
    assert.equal(await openGame(app),'ready');
    assert.equal(await scene(app).getAttribute('data-camera'),'broadcast');
    const canvas=await canvasHandle(app);
    assert.ok(await canvas.evaluate(node=>{
      const context=node.getContext('webgl2');
      return node.width>0&&node.height>0&&!!context&&!context.isContextLost();
    }),'The canvas has a live native WebGL2 context');
    const sample=()=>app.page.evaluate(()=>globalThis.__schoolBroadcastFrames??[]);
    await canvas.evaluate(node=>node.scrollIntoView({block:'center',inline:'nearest',behavior:'instant'}));
    await advance(app,160);await expectTick(app,0);
    if(cadence==='regular'){
      const brand=pitch(app).locator('.heading .eyebrow');
      await brand.waitFor({state:'attached'});
      assert.equal((await brand.textContent()).trim(),'ΛΕΥΤΕΡΙΑ FC · ΣΧΟΛΗ ΠΟΔΟΣΦΑΙΡΟΥ');
      assert.equal(await brand.isVisible(),!viewport.touch,'The existing compact phone layout hides the game eyebrow');
      app.state.clubBrand=await assertFootballClubBrand(app.page);
      await captureNativeCanvas(viewport.name+'-greek-club-pitch',canvas);
      if(!viewport.touch){
        for(const [kind,text] of [['board','ΛΕΥΤΕΡΙΑ FC'],['kit','ΛΕΥΤΕΡΙΑ']]){
          const url=await app.page.evaluate(([surface,label])=>window.__footballClubBrandPng(surface,label),[kind,text]);
          await saveNativePng('greek-club-'+kind,url);
        }
      }
    }
    const rect=await canvas.boundingBox(),boot=(await sample()).at(-1);
    assert.ok(rect&&boot?.receiver&&boot.carrier===1&&!boot.adapted);
    if(cadence==='regular'){
      const low=footballCameraPose('player',app.scenario,{x:app.scenario.width/2,y:app.scenario.height/2},rect.width/rect.height);
      const rx=[low.position.x,low.position.y,low.position.z];
      const goal=[app.scenario.width/200-.27,.65,0];
      app.state.stadiumLed=await assertStadiumLedGeometry(app.page,app.scenario.width,app.scenario.height,
        [{from:boot.position,to:boot.ball},{from:rx,to:goal}]);
    }
    assert.equal(rect.width/rect.height,boot.aspect);
    const [x,y]=boot.receiver,clientX=rect.x+(1+x)*rect.width/2,clientY=rect.y+(1-y)*rect.height/2;
    assert.ok(Math.max(Math.abs(x),Math.abs(y))<1,'Native receiver pick has an in-canvas target');
    assert.equal(await canvas.evaluate((node,p)=>document.elementFromPoint(p.x,p.y)===node,{x:clientX,y:clientY}),true,
      'The real pointer lands on the canvas from its final camera projection');
    if(viewport.touch)await app.page.touchscreen.tap(clientX,clientY);
    else await app.page.mouse.click(clientX,clientY);
    await expectTick(app,1,'Broadcast native pick issues the deliberate pass');
    if(cadence==='unfit'){
      const narrow=await canvas.evaluate(node=>{
        node.style.setProperty('inline-size','2px','important');
        const rect=node.getBoundingClientRect();
        return {width:rect.width,height:rect.height};
      });
      assert.equal(narrow.width,2,'The actual CSS box is narrow before advancing the flight clock');
      assert.ok(narrow.width/narrow.height<.02);
      // The public quality control invokes the existing synchronous resize
      // path. Do not rely on native ResizeObserver delivery being in lockstep
      // with the independent fixture clock, or replace the production camera.
      await app.page.getByTestId('football-iq-graphics-quality').selectOption('economy');
      assert.equal(await canvas.evaluate(node=>node.width),2,'The real framebuffer resizes before the first sampled narrow draw');
      await expectTick(app,1,'Presentation resizing must not advance canonical play');
      app.state.narrowCanvas=narrow;
    }
    await advance(app,16);
    if(cadence==='stall'){
      await app.page.clock.fastForward(80); // Flight.
      await advance(app,32);              // Observe the first catch.
      await app.page.clock.fastForward(80); // Catch recovery.
    }
    await advance(app,500);
    if(cadence==='unfit'){
      await canvas.evaluate(node=>node.style.removeProperty('inline-size'));
      await app.page.getByTestId('football-iq-graphics-quality').selectOption('auto');
      await advance(app,32);
      const restored=(await sample()).at(-1);
      const surface=await canvas.evaluate(node=>{
        const rect=node.getBoundingClientRect();return rect.width/rect.height;
      });
      assert.ok(surface>.02&&Math.abs(restored.aspect-surface)<1e-8,'The native camera returns to the restored CSS aspect');
      app.state.narrowCanvas.restoredAspect=restored.aspect;
    }
    const frames=await sample(),flight=frames.filter(frame=>frame.tick===1&&frame.carrier===null);
    const caught=frames.find(frame=>frame.carrier===4);
    assert.ok(flight.length&&caught,'The native draws observe airborne flight and receipt');
    assert.ok(boot.time<=flight[0].time&&flight.at(-1).time<=caught.time);
    for(const frame of [boot,...flight,caught]){
      assert.ok(frame.draws>0,'An actual WebGL draw completed');
      assert.ok([...frame.position,...frame.look,...frame.ball,...frame.ndc].every(Number.isFinite));
    }
    assert.ok(Math.hypot(...caught.ball.map((v,i)=>v-boot.ball[i]))>2,'The observed object moves with the pass');
    assert.equal(caught.adapted,false,'Possession does not use airborne framing');
    const distance=(a,b)=>Math.hypot(...a.map((v,i)=>v-b[i]));
    const direction=frame=>new Vector3(...frame.look).sub(new Vector3(...frame.position)).normalize();
    const previous=flight.at(-1);
    if(cadence==='reduced'||cadence==='unfit'){
      assert.deepEqual(caught.position,caught.legacyPosition,'Reduced motion and prior safety abstention use legacy immediately');
      assert.deepEqual(caught.look,caught.legacyLook);
    }else{
      const allowed=16*caught.delta;
      assert.ok(distance(previous.position,caught.legacyPosition)>allowed+.05,
        'The old direct switch would visibly exceed the agreed normal catch step');
      assert.ok(distance(previous.position,caught.position)<=allowed+1e-10,
        'The first caught draw starts from the actual previous flight pose without a jump');
      assert.ok(distance(previous.look,caught.look)<=8*caught.delta+1e-10);
      await advance(app,800);
      const recovery=(await sample()).filter(frame=>frame.time>=caught.time&&frame.carrier===4);
      assert.ok(recovery.length>3,'An actual sequence of catch recovery draws was recorded');
      if(cadence==='stall')assert.ok(recovery.slice(1).some((frame,i)=>
        frame.delta===.05&&frame.time-recovery[i].time>=70),'Actual recovery draws span a clamped stall');
      const final=recovery.at(-1);
      const converged=recovery.findIndex(frame=>distance(frame.position,frame.legacyPosition)<=.001&&
        distance(frame.look,frame.legacyLook)<=.001);
      assert.ok(converged>0&&recovery[converged].time-caught.time<=1200,'Stationary camera recovers within 1.2 seconds');
      for(let i=0;i<=converged;i++){
        const frame=recovery[i],last=i?recovery[i-1]:previous;
        assert.equal(frame.adapted,false);
        assert.ok(distance(last.position,frame.position)<=16*frame.delta+1e-9,'Each rendered position step is bounded');
        assert.ok(distance(last.look,frame.look)<=8*frame.delta+1e-9,'Each rendered look step is bounded');
        assert.ok(direction(last).angleTo(direction(frame))<=2*Math.PI/180,'View direction has no catch cut');
      }
      assert.ok(distance(final.position,final.legacyPosition)<=.001&&distance(final.look,final.legacyLook)<=.001);
      app.state.catchTransition={oldPositionStep:distance(previous.position,caught.legacyPosition),
        firstPositionStep:distance(previous.position,caught.position),firstLookStep:distance(previous.look,caught.look),
        settledMs:recovery[converged].time-caught.time,draws:converged+1};
    }
    const adapted=flight.filter(frame=>frame.adapted);
    if(cadence==='unfit'){
      const narrow=flight.filter(frame=>frame.aspect<.02);
      assert.ok(narrow.length,'A real canvas resize made the framing corridor too narrow');
      for(const frame of narrow){
        assert.equal(frame.adapted,false,'An unfit adaptive shot abstains');
        assert.deepEqual(frame.position,frame.legacyPosition);
      }
    }else{
      assert.equal(adapted.length,flight.length,'Every sampled ordinary flight frame has a verified adaptive pose');
      for(const frame of adapted){
        assert.ok(Math.hypot(...frame.position.map((v,i)=>v-frame.look[i]))<=32,'Actual adaptive pose obeys the cap');
        assert.equal(frame.bounds.length,8);
        for(const [x,y,z] of frame.bounds)assert.ok(Math.max(Math.abs(x),Math.abs(y))<=.82&&z>-1&&z<1,
          'Occupied ball bounds project inside the final rendered shot');
      }
      const inset=coords=>Math.max(Math.abs(coords[0]),Math.abs(coords[1]));
      assert.ok(adapted.some(frame=>inset(frame.legacyNdc)-inset(frame.ndc)>.08),
        'An actual flight position is easier to see than with the legacy shot');
      if(cadence==='reduced')
        assert.ok(flight.every(frame=>frame.amount===1&&frame.position.every((v,i)=>v===frame.desiredFlight[i])),
          'Reduced motion snaps to the verified flight goal');
      else{
        assert.ok(flight.some(frame=>frame.amount>0&&frame.amount<1),'Normal motion samples an interpolated flight');
        if(cadence==='stall')assert.ok(flight.some(frame=>frame.delta===.05&&frame.elapsed>=70),
          'A fixture-clock gap advances the ball while camera delta is clamped');
        if(cadence==='regular')assert.ok(flight.every(frame=>frame.delta<.05),'Regular draws avoid the stall clamp');
      }
    }
    if(cadence==='regular'&&!viewport.touch){
      const settledTick=await tick(app),pause=app.page.getByTestId('football-iq-toggle-pause');
      await clickSchoolControl(app,pause);await advance(app,16);
      await clickSchoolControl(app,pause);await advance(app,16);await expectTick(app,settledTick);
    }
    const detailFrames=(await sample()).filter(frame=>frame.time<=caught.time||frame.carrier===4);
    let motionChecks=0;
    for(let i=0;i<detailFrames.length;i++){
      const frame=detailFrames[i],previous=i?detailFrames[i-1]:null;
      for(const player of frame.lod){
        const prior=previous?.lod.find(p=>p.id===player.id);
        const expected=player.final<11?true:player.final>13?false:prior?.near??player.near;
        assert.equal(player.near,expected,'The actual drawn camera determines the detail level');
        assert.equal(player.far,!expected,'The shared rig draws exactly one body mesh');
        assert.equal(player.sharedJersey,true,'Both real mesh levels use the same branded jersey atlas');
        assert.equal(player.face,player.final<9,'The face uses actual camera distance');
        if(prior&&cadence!=='reduced'&&cadence!=='unfit'&&frame.time<=caught.time&&frame.delta>0){
          const travelled=Math.hypot(player.root[0]-prior.root[0],player.root[2]-prior.root[2]);
          if(travelled>1e-5){
            // Compare the rendered rig against one integration from its previous
            // measured position and pace. Sampling only the final stride loses acceleration.
            const oneStep=nextFootballMotion({phase:prior.phase,pace:prior.pace,stride:0,turn:0,lean:0},
              travelled,frame.delta,0);
            assert.ok(Math.abs(player.pace-oneStep.pace)<1e-8,'Pace settles once per rendered frame');
            assert.ok(Math.abs(player.phase-oneStep.phase)<1e-8,'Motion advances exactly once per rendered frame');
            motionChecks++;
          }
        }
      }
    }
    if(cadence==='regular')assert.ok(motionChecks>0,'An actual moving player exercised the pose assertion');
    if(cadence==='reduced'){
      const witness=flight.flatMap(frame=>frame.lod).find(p=>p.id===3&&p.legacy>13&&p.final<11&&
        p.centre.every(v=>Number.isFinite(v)&&Math.abs(v)<1));
      assert.ok(witness,'A visible player straddles both real camera thresholds');
      assert.ok(witness.near&&!witness.far,'Near topology draws even though the legacy camera is distant');
      app.state.lodWitness=witness;
    }
    app.state.broadcast={boot,firstFlight:flight[0],lastFlight:flight.at(-1),caught,
      observed:flight.length,adapted:adapted.length,
      clampedFlight:flight.find(frame=>frame.delta===.05&&frame.elapsed>=70)??null};
    const assist=app.page.getByTestId('football-iq-assisted-controls');
    await clickSchoolControl(app,assist.locator('summary'));
    for(let expected=1+await tick(app);expected<=app.scenario.tick_limit;expected++){
      await clickSchoolControl(app,app.page.getByRole('button',{name:'Αναμονή',exact:true}));
      await expectTick(app,expected);await advance(app,100);
    }
    assert.equal(app.state.submissions.length,0);
    await clickSchoolControl(app,app.page.getByRole('button',{name:'Επιβεβαίωση αποτελέσματος',exact:true}));
    await app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}).waitFor();
    await clickSchoolControl(app,app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}));
    await app.page.getByTestId('football-iq-review-open').waitFor();
    assert.equal(app.state.starts,1);assert.equal(app.state.submissions.length,2);
    const [first,retry]=app.state.submissions;
    assert.deepEqual(retry,first);
    assert.deepEqual(first.commands,[
      {tick:1,action:'pass',x:0,y:0,target:4},
      ...Array.from({length:app.scenario.tick_limit-1},(_,i)=>({tick:i+2,action:'wait',x:0,y:0,target:0}))
    ]);
    const result=replayPassing(app.scenario,first.commands);
    assert.deepEqual(result.evidence.map(pass=>pass.outcome),['received']);
    broadcastTrace??=result;
    assert.deepEqual(result,broadcastTrace,'Observation and presentation cadence do not change canonical replay');
  });

  for(const reason of ['expiry','navigation','role'])await runCase('phone-cancel-'+reason,viewports[0],
    {definition:{...controlsDefinition,tick_limit:100},expiresIn:reason==='expiry'?5000:600000,
      roles:reason==='role'?['player','parent']:['player']},async app=>{
      assert.equal(await openGame(app),'ready');await camera(app,'tactical');
      await beginStick(app,.7,.5);const oldCanvas=await canvasHandle(app);
      if(reason==='expiry'){
        await advance(app,6000);await app.page.getByRole('heading',{name:'Η προσπάθεια έληξε',exact:true}).waitFor();
        assert.equal(await app.page.getByTestId('football-iq-toggle-pause').count(),0);
      }else if(reason==='navigation'){
        await app.page.getByTestId('bottom-tab-profile').click();
        await app.page.waitForURL(url=>url.searchParams.get('tab')==='profile');
      }else{
        // Role selection belongs to sign-in. End the old page with live input
        // and check the canvas before destroying its document.
        assert.equal(await app.page.getByTestId('role-switcher').count(),0);
        await app.page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
      }
      await touch(app,'touchEnd',[]);await disposed(oldCanvas,app);
      if(reason==='role'){
        app.state.activeRole='parent';
        await app.page.evaluate(()=>localStorage.setItem('mobile_token','synthetic-school-parent'));
        await app.page.goto(origin+'/app?tab=more',{waitUntil:'networkidle'});
        await app.page.getByTestId('mobile-more-workspace').waitFor();
        assert.equal(await app.page.getByTestId('football-iq-field').count(),0);
        assert.equal(app.state.requests.some(r=>r.endpoint==='/api/mobile/auth/switch-role'),false);
        // The revoked player session is denied even after the parent has signed in.
        assert.equal(await app.page.evaluate(async()=>(await fetch('/api/mobile/auth/me',{
          headers:{Authorization:'Bearer synthetic-school-player'},cache:'no-store'
        })).status),401);
      }
      const requests=app.state.requests.filter(request=>request.endpoint.includes('/football-iq/passing')).length;
      await advance(app,1000);assert.equal(app.state.requests.filter(request=>request.endpoint.includes('/football-iq/passing')).length,requests);
      assert.equal(app.state.starts,1);assert.equal(app.state.submissions.length,0,'Cancelled run cannot submit later');
      if(reason==='role')assert.equal(await app.page.getByTestId('mobile-app').getAttribute('data-mobile-role'),'parent','Old bearer denial cannot invalidate the new role');
    });

  for(const [viewport,offset] of [[viewports[0],0],[viewports[1],0],[viewports[1],564]]){
    const roofBoundary={...controlsDefinition,actors:controlsDefinition.actors.map(actor=>
      actor.id===1?{...actor,start:{x:50,y:2000+offset}}:actor)};
    await runCase(viewport.name+'-roof-sightline'+(offset?'-seam':''),viewport,
      {definition:roofBoundary,observeRoof:true,reducedMotion:'reduce'},async app=>{
      assert.equal(await openGame(app),'ready');
      await camera(app,'follow');await advance(app,180);
      const sample=()=>app.page.evaluate(()=>globalThis.__stadiumRoofFrames??[]);
      const witness=(await sample()).find(frame=>frame.mode==='follow'&&Math.abs(frame.pose[0]+34.7)<.015);
      assert.ok(witness,'Native camera reached the previously obstructed position');
      assert.ok(witness.hidden.includes('Stadium roof z -1 0'),'Only the independently tested roof geometry can be cut');
      if(!offset){
        assert.ok(!witness.hidden.includes('Stadium roof z -1 1'),'One nearby roof section survives the actual obstruction');
        assert.ok(witness.eaveCentres.some(([x,z])=>Math.abs(x+34.22)<.015&&z>0),'Matching near eave still has an active instance');
        assert.ok(!witness.eaveCentres.some(([x,z])=>Math.abs(x+34.22)<.015&&z<0),'The offending eave instance is removed');
      }
      for(const hits of witness.hits){
        assert.ok(hits.roof.length&&hits.roof.every(name=>witness.hidden.includes(name)),
          'The authored roof triangles on the real ball, body and goal rays are not drawn');
        assert.deepEqual(hits.eaves,[],'No active trim instance remains in front of real play');
        assert.deepEqual(hits.backing,[],'No visible backing triangles cover the real play targets');
      }
      assert.equal(witness.eaveCentres.length,8-witness.hidden.length);
      assert.ok(witness.drawn.length<=9&&witness.drawn.includes('Stadium eaves')&&
        witness.drawn.every(name=>!witness.hidden.includes(name))&&witness.led===6);
      assert.ok(!witness.hidden.some(name=>name.startsWith('Stadium roof z 1 ')),'Far overhead sectors are not blanket-hidden');
      assert.ok(witness.drawn.some(name=>name.startsWith('Stadium roof z 1 ')),'Native draw callbacks confirm far roof geometry still draws');
      await captureNativeCanvas(viewport.name+'-roof-sightline'+(offset?'-seam':''),await canvasHandle(app));
      const canvas=await canvasHandle(app);
      const before=await canvas.evaluate(node=>node.getBoundingClientRect().width);
      await app.page.setViewportSize({width:viewport.touch?460:1180,height:viewport.height});
      const after=await canvas.evaluate(node=>node.getBoundingClientRect().width);
      assert.notEqual(after,before,'The real CSS canvas width changed');
      // The public quality path invokes the same resize synchronously, even
      // when the synthetic clock stalls the native ResizeObserver callback.
      await app.page.getByTestId('football-iq-graphics-quality').selectOption('economy');await advance(app,180);
      const resized=(await sample()).findLast(frame=>frame.mode==='follow'&&Math.abs(frame.pose[0]+34.7)<.015&&
        Math.abs(frame.aspect-witness.aspect)>.001);
      assert.ok(resized,'A second native follow draw uses the new canvas aspect');
      assert.deepEqual(resized.hidden,witness.hidden,'Position-matched resize does not flicker roof state');
      assert.ok(resized.hits.every(hits=>hits.backing.length===0),'Resized play rays remain clear of visible backing');
      await camera(app,'player');await advance(app,120);
      const onPitch=(await sample()).findLast(frame=>frame.mode==='player');
      assert.ok(onPitch&&onPitch.hidden.length===0,'Player-eye view restores roof sectors on returning to the field');
      assert.ok(onPitch.drawn.length>0&&onPitch.drawn.length<=9&&onPitch.eaveCentres.length===8,'Native draw callbacks confirm restored roof geometry renders from the pitch');
      assert.ok(onPitch.hits.every(hits=>hits.backing.length===0),'Restored Player view remains clear of visible backing');
      app.state.overhead={witness,resized,onPitch};
      await expectTick(app,0);assert.equal(app.state.starts,1);assert.equal(app.state.submissions.length,0);
    });
  }

  for(const viewport of viewports){
    let lite;
    for(const noUpper of [true,false]){
      await runCase(viewport.name+'-upper-deck-'+(noUpper?'control':'premium'),viewport,
        {observeUpper:true,noUpper,reducedMotion:'reduce'},async app=>{
          assert.equal(await openGame(app),'ready');
          const snapshot=async mode=>(await app.page.evaluate(()=>globalThis.__stadiumUpperFrames??[])).findLast(frame=>frame.mode===mode);
          const frames={};
          for(const mode of ['broadcast','follow','player']){
            if(mode!=='broadcast')await camera(app,mode);
            await advance(app,180);
            const frame=await snapshot(mode);
            assert.ok(frame&&frame.targets>0,'An actual frame contains at least one visible play target');
            assert.equal(frame.blocked,false,'A premium tier or backing cannot cover a visible ball, player or goal target');
            assert.equal(frame.hasDeckMap,false);assert.equal(frame.total,noUpper?0:8);
            assert.equal(frame.backingTotal,noUpper?0:8);
            if(!noUpper){
              assert.ok(frame.endDrawn.length>0,'Goal-end tiers draw in the existing '+mode+' view');
              if(mode==='follow'||mode==='player'){
                assert.ok(frame.endDrawn.some(name=>name.startsWith('Stadium upper deck end 1 ')),
                  'The far goal-end tier participates at the unchanged '+mode+' camera');
                assert.ok(frame.backingDrawn.some(name=>name.startsWith('Stadium backing end 1 ')),
                  'Actual far goal-end backing draws at the unchanged '+mode+' camera');
              }
            }
            frames[mode]=frame;
            if(mode==='broadcast'){
              if(!noUpper)assert.ok(frame.drawn.length>0,'The new tier must be drawn in real Broadcast view');
              await captureNativeCanvas(viewport.name+'-upper-deck-'+(noUpper?'control':'premium'),await canvasHandle(app));
            }else if(mode==='follow'&&!noUpper&&!viewport.touch){
              await captureNativeCanvas('desktop-upper-deck-follow',await canvasHandle(app));
            }
          }
          if(noUpper)lite=frames;
          else for(const mode of ['broadcast','follow','player']){
            const before=lite?.[mode],after=frames[mode];
            assert.ok(before,'A matched no-tier frame was measured first');
            assert.deepEqual(after.pose,before.pose,'The premium tier may not reposition the actual camera');
            assert.equal(after.aspect,before.aspect);
            assert.ok(after.calls-before.calls<=24,'At most twenty-four extra native draw calls');
            assert.ok(after.triangles-before.triangles<=12000,'At most 12,000 extra submitted triangles');
            assert.ok(after.textures-before.textures<=0,'The upper tier may not allocate extra textures');
          }
          app.state.upperDeckFrames=frames;
          await expectTick(app,0);assert.equal(app.state.starts,1);assert.equal(app.state.submissions.length,0);
        });
    }
  }

  if(report.failures.length)throw new Error(`Player school 3D acceptance failed: ${report.failures.map(failure=>failure.name).join(', ')}. See ${path.join(artifacts,'player-school-3d-report.json')}`);
  return report;
}
