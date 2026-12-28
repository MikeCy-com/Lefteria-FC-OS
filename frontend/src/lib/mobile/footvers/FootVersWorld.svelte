<script lang="ts">
  import {onMount,tick as tickDom} from 'svelte';
  import {page} from '$app/state';
  import type {MobileAuthController} from '../controller';
  import {category,running,stateLabel,when,withoutPlacements,type World,type Business,type Presence} from './world';
  import {continuous,deadline,serverNow,type WorldClock} from './world-clock';
  import WorldMap from './WorldMap.svelte';
  import WorldBusiness from './WorldBusiness.svelte';
  import FootVersAlerts from './FootVersAlerts.svelte';
  import './world.css';

  let {controller}:{controller:MobileAuthController}=$props();
  const tabs={map:'Χάρτης',meet:'Συναντήσεις',pages:'Επιχειρήσεις',alerts:'Ειδοποιήσεις'};
  type Section=keyof typeof tabs;
  let section=$state<Section>('map'),world=$state<World|null>(null);
  let busy=$state(false),loading=$state(true),error=$state(''),status=$state('');
  let chosen=$state(''),who=$state(''),meetingTime=$state(''),venueSearch=$state(''),filter=$state('');
  let peer=$state(''),shareSpeed=$state(false),duration=$state(15);
  type Session={id:string;recipient:string;until:number;person:string;speed:boolean;clock:WorldClock};
  let map=$state<WorldMap>(),now=$state(Date.now()),tick=$state(0);
  let active=$state.raw<Session|null>(null);
  let me=$state.raw<{latitude:number;longitude:number}|null>(null);
  let peers=$state.raw<Presence[]>([]);
  let residuals=$state.raw<Pick<Presence,'id'|'display_name'>[]>([]);
  let snapshotClock:WorldClock|null=null;
  let directoryTimer:ReturnType<typeof setTimeout>|undefined;
  let directoryUntil=0,paidUntil=0;
  let generation=0,readOperation=0,closed=false,reading=false,sending=false,lastFix=-Infinity;
  let pending:AbortController|undefined,upload:AbortController|undefined;
  let selfUntil=0,peerUntil=0,verified=false;
  let expiry:ReturnType<typeof setTimeout>|undefined;
  const venues=$derived(world?.businesses.filter(b=>b.state==='approved'&&world?.paid_listings&&
    b.campaigns.some(c=>c.kind==='listing'&&running(c,now)))??[]);
  const visible=$derived(venues.filter(b=>(!filter||filter===b.category)&&(b.name+' '+b.address).toLocaleLowerCase('el').includes(venueSearch.trim().toLocaleLowerCase('el'))));
  const selected=$derived(venues.find(b=>b.id===chosen));
  const peerName=$derived(world?.friends.find(f=>f.member_id===peer)?.display_name);
  const meetings=$derived(world?.meetups.filter(m=>Date.parse(m.starts_at)>now)??[]);
  const held=$derived(world?.held_meetups?.filter(m=>Date.parse(m.starts_at)>now)??[]);
  let meetingId='';
  const warn=(e:unknown)=>e instanceof Error && !(e instanceof TypeError)?e.message:'Η σύνδεση διακόπηκε. Δοκίμασε ξανά.';
  const foreground=()=>!closed && !document.hidden && document.hasFocus() && navigator.onLine && section==='map';
  function invalidateRead(){
    pending?.abort();pending=undefined;readOperation++;reading=false;
  }
  function forgetPeer(){
    peers=[];peerUntil=0;
  }
  // Use the same short upper bound as native. Time spent in transit counts
  // against the server's deadline. A device clock jump cannot restore a pin.
  function currentDirectory(t=performance.now()){
    return !!snapshotClock && continuous(snapshotClock,t) && t<directoryUntil;
  }
  function canShowPaid(t=performance.now()){
    return currentDirectory(t) && t<paidUntil;
  }
  function clearVenue(){
    chosen='';meetingId='';
  }
  function expireDirectory(){
    if(!world || !directoryUntil)return;
    const t=performance.now();
    if(currentDirectory(t) && (!paidUntil || t<paidUntil))return;
    clearTimeout(directoryTimer);
    directoryUntil=paidUntil=0;
    clearVenue();
    world=withoutPlacements(world);
  }
  function setDirectory(data:World,clock:WorldClock|null){
    clearTimeout(directoryTimer);
    const t=performance.now();
    directoryUntil=clock ? clock.sent+25_000 : 0;
    const limit=clock && data.paid_delivery_until ? deadline(clock,Date.parse(data.paid_delivery_until)) : 0;
    paidUntil=clock && limit>t && limit<=clock.sent+300_000 ? limit : 0;
    if(!currentDirectory(t))directoryUntil=paidUntil=0;
    if(paidUntil){
      world={...data,held_meetups:[]};
      if(chosen && !selected)clearVenue();
    }else{
      clearVenue();
      world=withoutPlacements(data,directoryUntil>0);
    }
    if(directoryUntil){
      const end=Math.min(directoryUntil,paidUntil||Infinity);
      directoryTimer=setTimeout(expireDirectory,Math.max(1,Math.ceil(end-t)));
    }
  }
  function valid(session:Session,t=performance.now()){
    return active===session && foreground() && continuous(session.clock,t) &&
      t<session.until && t<selfUntil;
  }
  // An independent watchdog clears stale points even if the next GET or
  // geolocation callback never arrives. A later GET cannot renew consent.
  function enforceExpiry(){
    clearTimeout(expiry);
    const session=active;
    if(!session)return;
    const t=performance.now();
    if(!valid(session,t)){void endSharing();return;}
    if(t>=peerUntil)forgetPeer();
    const next=Math.min(session.until,selfUntil,peerUntil||Infinity);
    expiry=setTimeout(enforceExpiry,Math.max(1,Math.ceil(next-t)));
  }
  function reconcile(data:World,clock:WorldClock|null){
    // Strip raw positions before publishing the directory, even when the OS
    // returns old leases for this device. These can be revoked, never resumed.
    const {presence,...directory}=data;
    setDirectory({...directory,presence:[]},clock);
    residuals=presence.filter(p=>p.id!==active?.id).map(({id,display_name})=>({id,display_name}));
    const session=active;
    if(!session)return;
    const match=presence.filter(p=>p.id===session.id);
    const row=match[0],t=performance.now();
    if(!clock || !valid(session,t) || !data.presence_enabled || match.length!==1 ||
       row.member_id!==session.recipient || row.display_name!==session.person ||
       !directory.friends.some(f=>f.member_id===session.recipient && f.display_name===session.person) ||
       !(deadline(clock,Date.parse(row.expires_at))>t)){
      void endSharing();return;
    }
    verified=true;
    forgetPeer();
    if(me && row.observed_at && row.latitude!=null && row.longitude!=null){
      const lat=Number(row.latitude),lon=Number(row.longitude),speed=Number(row.speed_kph??0);
      const seen=Date.parse(row.observed_at);
      const limit=Math.min(session.until,selfUntil,deadline(clock,Date.parse(row.expires_at)),
        deadline(clock,seen+30000),deadline(session.clock,seen+30000));
      if(Number.isFinite(seen) && seen<=serverNow(clock,t)+3000 && Math.abs(lat)<=90 &&
         Math.abs(lon)<=180 && speed>=0 && speed<=400 && limit>t){
        peerUntil=limit;peers=[row];
      }
    }
    enforceExpiry();
  }
  async function refresh(force=false){
    if(closed||document.hidden||(!force&&reading))return;
    invalidateRead();pending=new AbortController();const version=readOperation;reading=true;
    try{
      const {data,clock}=await controller.world.read(pending.signal);
      if(version!==readOperation||closed||document.hidden)return;
      if(!data||![data.businesses,data.friends,data.meetups,data.presence].every(Array.isArray))
        throw Error('Δεν ήταν δυνατή η επαλήθευση των στοιχείων.');
      snapshotClock=clock;
      now=clock?serverNow(clock):Date.now();
      reconcile(data,clock);
    }catch(e){
      if(version===readOperation&&!closed){
        clearTimeout(directoryTimer);clearVenue();
        world=null;residuals=[];loading=false;error=warn(e);void endSharing();
      }
    }finally{if(version===readOperation){reading=false;loading=false;}}
  }
  async function perform(task:()=>Promise<{updated:boolean}>,message:string){
    if(busy||closed)return false;
    busy=true;error='';status='';
    try{
      if(!(await task()).updated) throw Error('Η αλλαγή δεν επιβεβαιώθηκε.');
      status=message;await refresh(true);return true;
    } catch(e){error=warn(e);return false;} finally{busy=false;}
  }
  function change(tab:Section){
    if(tab!=='map' && active)void endSharing();
    section=tab;error='';status='';
    if(tab!=='alerts')void refresh(true);
  }
  async function choose(id:string){
    if(!canShowPaid()||!venues.some(b=>b.id===id))return;
    chosen=id;
    await tickDom();document.getElementById('venue-card')?.scrollIntoView({block:'nearest'});
  }
  function openMeeting(b:Business){
    if(!canShowPaid()||!venues.some(v=>v.id===b.id))return;
    chosen=b.id;meetingId='';change('meet');
  }
  async function invite(){
    if(!canShowPaid()||!world?.meetups_enabled||!selected||!world.friends.some(f=>f.member_id===who))return;
    const time=new Date(meetingTime);
    if(!Number.isFinite(time.getTime()) || time.getTime()<=now || time.getTime()>now+30*86400000 ||
      !selected.campaigns.some(c=>c.kind==='listing'&&running(c,time.getTime()))){
      error='Διάλεξε μελλοντική ώρα εντός 30 ημερών, πριν λήξει η προβολή του χώρου.';return;
    }
    meetingId ||=crypto.randomUUID();
    if(await perform(()=>controller.world.invite({id:meetingId,member_id:who,business_id:chosen,starts_at:time.toISOString()}),'Η πρόσκληση στάλθηκε.')){
      who='';meetingTime='';meetingId='';
    }
  }
  async function reply(id:string,decision:'accept'|'decline'|'cancel'){
    if(busy || (decision==='cancel' && !confirm('Ακύρωση συνάντησης;')))return;
    expireDirectory();
    const ordinary=canShowPaid() && meetings.some(m=>m.id===id);
    if(!currentDirectory() || (!ordinary && (decision==='accept' || !held.some(m=>m.id===id)))){
      error='Τα στοιχεία άλλαξαν. Ανανέωσε τις συναντήσεις.';
      return;
    }
    const notice={accept:'Αποδέχτηκες την πρόσκληση.',decline:'Αρνήθηκες την πρόσκληση.',cancel:'Η συνάντηση ακυρώθηκε.'};
    await perform(()=>controller.world.respond({id,decision}),notice[decision]);
  }
  // Never wait for the network to clear the private state. A late start
  // response is revoked by its exact ID even if this view has been closed.
  async function endSharing(id=active?.id){
    if(!id || id===active?.id){
      generation++;invalidateRead();clearTimeout(expiry);upload?.abort();upload=undefined;
      active=null;me=null;forgetPeer();verified=false;selfUntil=0;
      sending=false;lastFix=-Infinity;shareSpeed=false;peer='';
    }
    if(!id)return;
    try{
      const result=await controller.world.stop({id});
      if(!result.updated)throw Error();
      residuals=residuals.filter(item=>item.id!==id);
    }catch{
      if(!closed)error='Η αποστολή σταμάτησε στη συσκευή. Η ανάκληση δεν επιβεβαιώθηκε. Ανανέωσε για νέα προσπάθεια.';
    }
  }
  async function blockSharingPartner(){
    if(!active)return;
    const {recipient,person}=active;
    // Drop both markers and stop uploads before the block dialog can pause JS.
    void endSharing();
    await tickDom();
    if(!foreground()||!confirm('Η κοινοποίηση σταμάτησε στη συσκευή. Να αποκλειστεί ο χρήστης «'+person+' · '+recipient.slice(0,6)+'»;'))return;
    busy=true;status='';
    try{
      await controller.changeFanRelationship(recipient,'block');
      status='Ο αποκλεισμός καταχωρίστηκε.';
      await refresh(true);
    }catch(e){if(!closed)error=warn(e);}
    finally{busy=false;}
  }
  function updatePosition(){
    const session=active,epoch=generation;
    if(!session || !verified || sending || !valid(session) || performance.now()-lastFix<10000)return;
    sending=true;lastFix=performance.now();
    const requested=Date.now();
    const failed=()=>{
      if(epoch!==generation)return;
      void endSharing();error='Η κοινοποίηση σταμάτησε. Έλεγξε το σήμα, την ώρα και την άδεια τοποθεσίας.';
    };
    try{navigator.geolocation.getCurrentPosition(async fix=>{
      if(epoch!==generation)return;
      const {latitude,longitude,speed}=fix.coords;
      const stamp=fix.timestamp;
      // Even a future-dated device reading gets at most 30 seconds from
      // the start of this one-shot request on the local monotonic clock.
      const remaining=Math.min(session.until,lastFix+30000,deadline(session.clock,stamp+30000));
      if(!valid(session)||!Number.isFinite(stamp)||stamp<requested||stamp>serverNow(session.clock)+3000||
        remaining<=performance.now()||!(Math.abs(latitude)<=90 && Math.abs(longitude)<=180)){
        failed();return;
      }
      const point={latitude:Number(latitude.toFixed(4)),longitude:Number(longitude.toFixed(4))};
      try{
        upload=new AbortController();
        const result=await controller.world.sample({id:session.id,...point,
          observed_at:new Date(stamp).toISOString(),
          speed_kph:session.speed && speed!==null && Number.isFinite(speed) && speed>=0 && speed<=111 ? Math.round(speed*3.6):null},
          upload.signal);
        if(epoch!==generation)return;
        if(!result.updated||!valid(session)||remaining<=performance.now()){failed();return;}
        upload=undefined;selfUntil=remaining;me=point;sending=false;
        enforceExpiry();void refresh(true);
      }catch{failed();}
    },failed,{enableHighAccuracy:true,maximumAge:0,timeout:8500});}catch{failed();}
  }
  async function begin(){
    if(!world?.presence_enabled || busy || active || !peerName || !foreground() ||
       ![5,15,30,60].includes(duration))return;
    if(!window.isSecureContext||!navigator.geolocation){error='Η τοποθεσία δεν είναι διαθέσιμη σε αυτή τη συσκευή.';return;}
    const name=peerName,speed=shareSpeed,recipient=peer,minutes=duration;
    const label=name+' · '+recipient.slice(0,6);
    if(!confirm('Κοινοποίηση '+(speed?'τοποθεσίας και ταχύτητας':'τοποθεσίας')+' στο άτομο «'+label+'» για '+minutes+' λεπτά όσο ο χάρτης είναι ανοιχτός;')||!foreground())return;
    const epoch=++generation;busy=true;status='';error='';invalidateRead();
    try{
      const {data:lease,clock}=await controller.world.start({member_id:recipient,minutes});
      const t=performance.now();
      const until=clock?Math.min(clock.sent+minutes*60000,deadline(clock,Date.parse(lease.expires_at))):-Infinity;
      if(epoch!==generation || !foreground() || !clock || !continuous(clock,t) || until<=t){
        if(epoch===generation)error='Δεν επιβεβαιώθηκε η διάρκεια της άδειας. Η κοινοποίηση δεν ξεκίνησε.';
        void endSharing(lease.id);return;
      }
      active={id:lease.id,recipient,until,person:name,speed,clock};
      tick=t;selfUntil=Math.min(until,clock.sent+25000);
      enforceExpiry();
      // Confirm the specific lease and current contact before requesting a fix.
      await refresh(true);
      if(generation===epoch && active && verified)updatePosition();
    }catch(e){if(epoch===generation){error=warn(e);void endSharing();}}
    finally{busy=false;}
  }
  function hide(){
    clearTimeout(directoryTimer);directoryUntil=paidUntil=0;clearVenue();
    void endSharing();world=null;residuals=[];snapshotClock=null;
  }
  onMount(()=>{
    if(page.url.searchParams.get('panel')==='meet')section='meet';
    const actor=controller.getState().user?.id;
    const unsubscribe=controller.subscribe(state=>{
      if(state.user?.id!==actor||state.user?.role!=='fan'||!state.user.current_role_available){
        closed=true;hide();
      }
    });
    const resume=()=>{if(!document.hidden && navigator.onLine)void refresh(true);};
    const visibility=()=>{if(document.hidden)hide();else resume();};
    const interrupt=()=>{if(active || (busy && section==='map'))void endSharing();};
    const offline=()=>{hide();loading=false;error='Χάθηκε η σύνδεση. Η κοινοποίηση σταμάτησε.';};
    const handlers=new AbortController(),options={signal:handlers.signal};
    document.addEventListener('visibilitychange',visibility,options);
    document.addEventListener('freeze',hide,options);
    document.addEventListener('resume',resume,options);
    window.addEventListener('pagehide',hide,options);
    window.addEventListener('pageshow',resume,options);
    window.addEventListener('blur',interrupt,options);
    window.addEventListener('focus',resume,options);
    window.addEventListener('offline',offline,options);
    window.addEventListener('online',resume,options);
    const interval=setInterval(()=>{
      tick=performance.now();
      expireDirectory();
      now=snapshotClock?serverNow(snapshotClock,tick):Date.now();
      if(active){enforceExpiry();updatePosition();}
    },1000);
    const sync=setInterval(()=>{if(!busy&&section!=='alerts')void refresh();},8000);
    void refresh();
    return ()=>{closed=true;unsubscribe();handlers.abort();clearInterval(interval);clearInterval(sync);hide();};
  });
</script>

<section class="fv-world">
  <header class="row heading"><div><small>FootVers · {tabs[section]}</small><h1>Η παρέα μου</h1></div>
    <button class="secondary" disabled={busy||loading} onclick={()=>{error='';void refresh(true);}}>Ανανέωση</button>
  </header>
  <nav aria-label="Η παρέα μου">
    {#each Object.entries(tabs) as [key,title]}
      <button aria-pressed={section===key} disabled={busy} onclick={()=>change(key as Section)}>{title}
        {#if key==='meet'&&[...meetings,...held].some(m=>m.incoming&&m.state==='pending')} <span>●</span>{/if}
      </button>
    {/each}
  </nav>
  {#if error}<p class="message" role="alert">{error}</p>{/if}
  {#if status}<p class="message" role="status">{status}</p>{/if}
  {#if active}
    <div class="sharing row" role="status">
      <div><b>● Κοινοποίηση · {active.person} · {active.recipient.slice(0,6)}</b><small>{active.speed?'Τοποθεσία και ταχύτητα':'Μόνο τοποθεσία'} · {Math.max(0,Math.ceil((active.until-tick)/60000))}′</small></div>
      <button class="primary" onclick={()=>void endSharing()}>Διακοπή</button>
      <button class="secondary" onclick={()=>void blockSharingPartner()}>Διακοπή και αποκλεισμός</button>
    </div>
  {/if}
  {#if section==='alerts'}
    <FootVersAlerts {controller}/>
  {:else if loading}<p role="status">Φόρτωση…</p>
  {:else if !world}
    <article><h2>Πρόσβαση στην κοινότητα</h2><p>Οι συναντήσεις, η τοποθεσία και η επαγγελματική προβολή χρειάζονται ενεργό προφίλ ενήλικου μέλους.</p>
    <a class="secondary" href="/app?tab=profile">Το προφίλ μου</a></article>
  {:else if section==='pages'}
    <WorldBusiness {world} {controller} {busy} {perform} {now} onMeet={openMeeting}/>
  {:else if section==='meet'}
    <a class="secondary" href="/app?tab=home&channel=community&view=friends">Άνοιγμα μηνυμάτων</a>
    {#if world.meetups_enabled}
      <article>
        <h2>Κανονίστε συνάντηση</h2><p>Η πρόσκληση περιέχει μόνο τον χώρο και την ώρα. Δεν χρειάζεται κοινοποίηση θέσης.</p>
        {#if venues.length&&world.friends.length}
          <form oninput={()=>meetingId=''} onsubmit={e=>{e.preventDefault();void invite();}}>
            <label>Χώρος<select required bind:value={chosen}><option value="">Επίλεξε χώρο</option>
              {#each venues as b}<option value={b.id}>{b.name} · {b.address}</option>{/each}</select></label>
            <label>Φίλος<select required bind:value={who}><option value="">Επίλεξε φίλο</option>
              {#each world.friends as friend}<option value={friend.member_id}>{friend.display_name} · {friend.member_id.slice(0,6)}</option>{/each}</select></label>
            <label>Ημέρα και ώρα στη συσκευή σου<input type="datetime-local" bind:value={meetingTime} required/></label>
            <button disabled={busy||!selected||!who||!meetingTime} class="primary">Αποστολή πρόσκλησης</button>
          </form>
        {:else}<p>{!venues.length?'Δεν υπάρχουν ενεργοί χώροι στον χάρτη.':'Για πρόσκληση χρειάζεται αμοιβαία φιλία.'}</p>{/if}
      </article>
    {:else}<p>Οι συναντήσεις είναι απενεργοποιημένες.</p>{/if}
    {#each meetings as m (m.id)}
      <article>
        <small>{m.incoming?'Από':'Προς'} {m.display_name} · {stateLabel(m.state)}</small>
        <h3>{m.business_name}</h3><p>{m.address} · {when(m.starts_at)}</p>
        {#if m.incoming && m.state==='pending'}
          <button class="primary" disabled={busy} onclick={()=>void reply(m.id,'accept')}>Αποδοχή</button>
          <button class="secondary" disabled={busy} onclick={()=>void reply(m.id,'decline')}>Άρνηση</button>
        {:else if m.state==='accepted'||m.state==='pending'}
          <button class="secondary" disabled={busy} onclick={()=>void reply(m.id,'cancel')}>Ακύρωση</button>
        {/if}
      </article>
    {/each}
    {#if held.length}
      <h2>Συναντήσεις σε αναμονή</h2>
      <p>Ο χώρος δεν είναι διαθέσιμος αυτή τη στιγμή. Μπορείς να αρνηθείς την πρόσκληση ή να ακυρώσεις τη συνάντηση.</p>
      {#each held as m (m.id)}
        <article>
          <small>{m.incoming?'Από':'Προς'} {m.display_name} · {stateLabel(m.state)}</small>
          <h3>{when(m.starts_at)}</h3>
          {#if m.incoming && m.state==='pending'}
            <button class="secondary" disabled={busy} onclick={()=>void reply(m.id,'decline')}>Άρνηση</button>
          {:else}
            <button class="secondary" disabled={busy} onclick={()=>void reply(m.id,'cancel')}>Ακύρωση</button>
          {/if}
        </article>
      {/each}
    {/if}
  {:else}
    <div class="split"><div>
      <WorldMap bind:this={map} venues={visible} {peers} {me} sharing={active!==null} select={id=>void choose(id)}/>
      {#if selected}
        <article id="venue-card"><small>Χορηγούμενο · {category(selected.category)}</small>
          <h2>{selected.name}</h2><p>{selected.address}</p><p>{selected.description}</p>
          {#if world.meetups_enabled}<button class="primary" onclick={()=>{if(selected)openMeeting(selected);}}>Συνάντηση εδώ</button>{/if}
        </article>
      {/if}
      {#each peers as p (p.id)}
        <button class="secondary" onclick={()=>map?.focusFriend(p)}>{p.display_name} · {p.speed_kph==null?'Στον χάρτη':Math.round(Number(p.speed_kph))+' χλμ/ώρα'}</button>
      {/each}
      {#if world.presence_enabled}
        <article><h2>Τοποθεσία με φίλο</h2>
          <p>Μόνο όταν το επιλέξετε και οι δύο. Η θέση ενημερώνεται όσο ο χάρτης μένει ανοιχτός. Λήγει σε 30″ χωρίς ενημέρωση. Δεν αποθηκεύεται διαδρομή.</p>
          {#if world.friends.length && !active}
            <label>Με ποιον<select bind:value={peer} onchange={()=>shareSpeed=false}><option value="">Επίλεξε φίλο</option>{#each world.friends as f}<option value={f.member_id}>{f.display_name} · {f.member_id.slice(0,6)}</option>{/each}</select></label>
            <label>Διάρκεια<select bind:value={duration}>{#each [5,15,30,60] as min}<option value={min}>{min} λεπτά</option>{/each}</select></label>
            <label class="inline"><input type="checkbox" bind:checked={shareSpeed}/> Κοινοποίηση και της ταχύτητάς μου</label>
            <button class="primary" disabled={busy||!peerName} onclick={()=>void begin()}>Έναρξη κοινοποίησης</button>
          {:else if !active}<a class="secondary" href="/app?tab=home&channel=community&view=friends">Βρες τους φίλους σου</a>
          {:else if !peers.length}<p>Περιμένουμε την αμοιβαία κοινοποίηση και πρόσφατη θέση.</p>{/if}
          {#each residuals as residual}
            <button class="secondary" onclick={()=>void endSharing(residual.id)}>Ανάκληση άδειας · {residual.display_name}</button>
          {/each}
        </article>
      {/if}
    </div>
    <div><h2>Μέρη για συνάντηση</h2>
      <label>Αναζήτηση χώρου<input type="search" bind:value={venueSearch} placeholder="Όνομα ή διεύθυνση"/></label>
      <label>Κατηγορία<select bind:value={filter}><option value="">Όλες</option>{#each ['cafe','restaurant','sport','other'] as key}<option value={key}>{category(key)}</option>{/each}</select></label>
      {#each visible as b (b.id)}
        <button class="venue-row" aria-pressed={chosen===b.id} onclick={()=>{if(canShowPaid()){map?.focusVenue(b);chosen=b.id;}}}>
          <small>Χορηγούμενο · {category(b.category)}</small><b>{b.name}</b><span>{b.address}</span>
        </button>
      {:else}<p>{world.paid_listings?'Δεν βρέθηκαν ενεργές καταχωρίσεις.':'Η προβολή χώρων δεν είναι ενεργή.'}</p>{/each}
      <button class="secondary" onclick={()=>change('pages')}>Πρόσθεσε την επιχείρησή σου</button>
    </div></div>
  {/if}
</section>
