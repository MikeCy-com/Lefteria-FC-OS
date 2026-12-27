<script lang="ts">
  import {onMount,tick} from 'svelte';
  import {page} from '$app/state';
  import type {MobileAuthController} from '../controller';
  import {category,running,stateLabel,when,type World,type Business} from './world';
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
  let map=$state<WorldMap>(),now=$state(Date.now());
  let active=$state<{id:string;until:number;person:string;speed:boolean}|null>(null);
  let me=$state<{latitude:number;longitude:number}|null>(null);
  let generation=0,readOperation=0,closed=false,reading=false,sending=false,lastFix=0;
  let pending:AbortController|undefined;
  const venues=$derived(world?.businesses.filter(b=>b.state==='approved'&&world?.paid_listings&&
    b.campaigns.some(c=>c.kind==='listing'&&running(c,now)))??[]);
  const visible=$derived(venues.filter(b=>(!filter||filter===b.category)&&(b.name+' '+b.address).toLocaleLowerCase('el').includes(venueSearch.trim().toLocaleLowerCase('el'))));
  const selected=$derived(venues.find(b=>b.id===chosen));
  const peers=$derived((world?.presence??[]).filter(p=>p.id===active?.id && p.latitude!=null && p.longitude!=null &&
    p.observed_at && now-Date.parse(p.observed_at)<30000 && Date.parse(p.expires_at)>now));
  const peerName=$derived(world?.friends.find(f=>f.member_id===peer)?.display_name);
  const meetings=$derived(world?.meetups.filter(m=>Date.parse(m.starts_at)>now)??[]);
  let meetingId='';
  const warn=(e:unknown)=>e instanceof Error && !(e instanceof TypeError)?e.message:'Η σύνδεση διακόπηκε. Δοκίμασε ξανά.';
  async function refresh(force=false){
    if(closed||document.hidden||(!force&&reading))return;
    pending?.abort();pending=new AbortController();const version=++readOperation;reading=true;
    try{
      const data=await controller.world.read(pending.signal);
      if(version!==readOperation||closed||document.hidden)return;
      if(!data||![data.businesses,data.friends,data.meetups,data.presence].every(Array.isArray))
        throw Error('Δεν ήταν δυνατή η επαλήθευση των στοιχείων.');
      world=data;
      if(active && (!data.presence_enabled||!data.presence.some(p=>p.id===active?.id))) void endSharing();
    }catch(e){
      if(version===readOperation&&!closed){world=null;error=warn(e);void endSharing();}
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
    chosen=id;
    await tick();document.getElementById('venue-card')?.scrollIntoView({block:'nearest'});
  }
  function openMeeting(b:Business){chosen=b.id;meetingId='';change('meet');}
  async function invite(){
    if(!world?.meetups_enabled||!selected||!world.friends.some(f=>f.member_id===who))return;
    const time=new Date(meetingTime);
    if(!Number.isFinite(time.getTime()) || time.getTime()<=Date.now() || time.getTime()>Date.now()+30*86400000 ||
      !selected.campaigns.some(c=>c.kind==='listing'&&running(c,time.getTime()))){
      error='Διάλεξε μελλοντική ώρα εντός 30 ημερών, πριν λήξει η προβολή του χώρου.';return;
    }
    meetingId ||=crypto.randomUUID();
    if(await perform(()=>controller.world.invite({id:meetingId,member_id:who,business_id:chosen,starts_at:time.toISOString()}),'Η πρόσκληση στάλθηκε.')){
      who='';meetingTime='';meetingId='';
    }
  }
  // The client has a single active recipient. Never resume location after
  // navigation, backgrounding, a refresh or an account change.
  async function endSharing(id=active?.id){
    if(!id || id===active?.id){
      generation++;me=null;active=null;lastFix=0;sending=false;shareSpeed=false;
      if(world)world={...world,presence:world.presence.filter(p=>p.id!==id)};
    }
    if(!id)return;
    try{
      await controller.world.stop({id});
      if(!closed&&!document.hidden)await refresh(true);
    }catch{if(!closed) error='Η αποστολή σταμάτησε στη συσκευή. Η ανάκληση δεν επιβεβαιώθηκε. Δοκίμασε ξανά.';}
  }
  function updatePosition(){
    if(!active||document.hidden||sending||closed||Date.now()-lastFix<10000)return;
    const session=active,epoch=generation;
    sending=true;lastFix=Date.now();
    const failed=()=>{
      if(epoch!==generation)return;
      sending=false;void endSharing();error='Η κοινοποίηση σταμάτησε. Έλεγξε το σήμα, την ώρα και την άδεια τοποθεσίας.';
    };
    navigator.geolocation.getCurrentPosition(async fix=>{
      if(epoch!==generation||closed||document.hidden||!active||session.id!==active.id)return;
      const {latitude,longitude,speed}=fix.coords;
      if(Date.now()>=session.until||Date.now()-fix.timestamp>25000){failed();return;}
      try{
        const result=await controller.world.sample({id:session.id,latitude,longitude,
          observed_at:new Date(fix.timestamp).toISOString(),
          speed_kph:session.speed && speed!==null && Number.isFinite(speed) && speed>=0 && speed<=111 ? Math.round(speed*3.6):null});
        if(epoch!==generation||closed||document.hidden)return;
        if(!result.updated){failed();return;}
        me={latitude,longitude};sending=false;void refresh(true);
      }catch{failed();}
    },failed,{enableHighAccuracy:true,maximumAge:0,timeout:8500});
  }
  async function begin(){
    if(!world?.presence_enabled || busy || active || !peerName)return;
    if(!window.isSecureContext||!navigator.geolocation){error='Η τοποθεσία δεν είναι διαθέσιμη σε αυτή τη συσκευή.';return;}
    const name=peerName,speed=shareSpeed,recipient=peer;
    if(!confirm('Κοινοποίηση '+(speed?'τοποθεσίας και ταχύτητας':'τοποθεσίας')+' στο άτομο «'+name+'» για '+duration+' λεπτά όσο ο χάρτης είναι ανοιχτός;'))return;
    const epoch=++generation;busy=true;status='';error='';
    try{
      const lease=await controller.world.start({member_id:recipient,minutes:duration});
      if(epoch!==generation||closed||document.hidden||section!=='map'){void endSharing(lease.id);return;}
      active={id:lease.id,until:Date.parse(lease.expires_at),person:name,speed};
      updatePosition();
    }catch(e){error=warn(e);}finally{busy=false;}
  }
  function hide(){
    pending?.abort();readOperation++;reading=false;world=null;void endSharing();
  }
  onMount(()=>{
    if(page.url.searchParams.get('panel')==='meet')section='meet';
    const visibility=()=>{if(document.hidden)hide();else void refresh(true);};
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',hide);
    const interval=setInterval(()=>{
      now=Date.now();
      if(active && now>=active.until)void endSharing();
      else if(active)updatePosition();
    },1000);
    const sync=setInterval(()=>{if(!busy&&(active||section==='meet'||section==='map'))void refresh();},8000);
    void refresh();
    return ()=>{closed=true;clearInterval(interval);clearInterval(sync);
      document.removeEventListener('visibilitychange',visibility);window.removeEventListener('pagehide',hide);hide();};
  });
</script>

<section class="fv-world">
  <header class="row heading"><div><small>FootVers · {tabs[section]}</small><h1>Η παρέα μου</h1></div>
    <button class="secondary" disabled={busy||loading} onclick={()=>{error='';void refresh(true);}}>Ανανέωση</button>
  </header>
  <nav aria-label="Η παρέα μου">
    {#each Object.entries(tabs) as [key,title]}
      <button aria-pressed={section===key} disabled={busy} onclick={()=>change(key as Section)}>{title}
        {#if key==='meet'&&meetings.some(m=>m.incoming&&m.state==='pending')} <span>●</span>{/if}
      </button>
    {/each}
  </nav>
  {#if error}<p class="message" role="alert">{error}</p>{/if}
  {#if status}<p class="message" role="status">{status}</p>{/if}
  {#if active}
    <div class="sharing row" role="status">
      <div><b>● Κοινοποίηση · {active.person}</b><small>{active.speed?'Τοποθεσία και ταχύτητα':'Μόνο τοποθεσία'} · {Math.max(0,Math.ceil((active.until-now)/60000))}′</small></div>
      <button class="primary" onclick={()=>void endSharing()}>Διακοπή</button>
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
              {#each world.friends as friend}<option value={friend.member_id}>{friend.display_name}</option>{/each}</select></label>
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
          <button class="primary" disabled={busy} onclick={()=>void perform(()=>controller.world.respond({id:m.id,decision:'accept'}),'Αποδέχτηκες την πρόσκληση.')}>Αποδοχή</button>
          <button class="secondary" disabled={busy} onclick={()=>void perform(()=>controller.world.respond({id:m.id,decision:'decline'}),'Αρνήθηκες την πρόσκληση.')}>Άρνηση</button>
        {:else if m.state==='accepted'||m.state==='pending'}
          <button class="secondary" disabled={busy} onclick={()=>{if(confirm('Ακύρωση συνάντησης;')) void perform(()=>controller.world.respond({id:m.id,decision:'cancel'}),'Η συνάντηση ακυρώθηκε.');}}>Ακύρωση</button>
        {/if}
      </article>
    {/each}
  {:else}
    <div class="split"><div>
      <WorldMap bind:this={map} venues={visible} {peers} {me} select={id=>void choose(id)}/>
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
            <label>Με ποιον<select bind:value={peer}><option value="">Επίλεξε φίλο</option>{#each world.friends as f}<option value={f.member_id}>{f.display_name}</option>{/each}</select></label>
            <label>Διάρκεια<select bind:value={duration}>{#each [5,15,30,60] as min}<option value={min}>{min} λεπτά</option>{/each}</select></label>
            <label class="inline"><input type="checkbox" bind:checked={shareSpeed}/> Κοινοποίηση και της ταχύτητάς μου</label>
            <button class="primary" disabled={busy||!peerName} onclick={()=>void begin()}>Έναρξη κοινοποίησης</button>
          {:else if !active}<a class="secondary" href="/app?tab=home&channel=community&view=friends">Βρες τους φίλους σου</a>
          {:else if !peers.length}<p>Περιμένουμε την αμοιβαία κοινοποίηση και πρόσφατη θέση.</p>{/if}
          {#each world.presence.filter(p=>p.id!==active?.id) as residual}
            <button class="secondary" onclick={()=>void endSharing(residual.id)}>Ανάκληση άδειας · {residual.display_name}</button>
          {/each}
        </article>
      {/if}
    </div>
    <div><h2>Μέρη για συνάντηση</h2>
      <label>Αναζήτηση χώρου<input type="search" bind:value={venueSearch} placeholder="Όνομα ή διεύθυνση"/></label>
      <label>Κατηγορία<select bind:value={filter}><option value="">Όλες</option>{#each ['cafe','restaurant','sport','other'] as key}<option value={key}>{category(key)}</option>{/each}</select></label>
      {#each visible as b (b.id)}
        <button class="venue-row" aria-pressed={chosen===b.id} onclick={()=>{map?.focusVenue(b);chosen=b.id;}}>
          <small>Χορηγούμενο · {category(b.category)}</small><b>{b.name}</b><span>{b.address}</span>
        </button>
      {:else}<p>{world.paid_listings?'Δεν βρέθηκαν ενεργές καταχωρίσεις.':'Η προβολή χώρων δεν είναι ενεργή.'}</p>{/each}
      <button class="secondary" onclick={()=>change('pages')}>Πρόσθεσε την επιχείρησή σου</button>
    </div></div>
  {/if}
</section>
