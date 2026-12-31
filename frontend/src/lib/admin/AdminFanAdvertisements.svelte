<script lang="ts">
  import ChoiceSearch from '../ui/ChoiceSearch.svelte';
  import AdminFanFeedMix from './AdminFanFeedMix.svelte';
  import ImageResolutionHint from '../ui/ImageResolutionHint.svelte';
  import RecordActions from '../public/RecordActions.svelte';
  import {onMount} from 'svelte';
  import type {AdminAuthController} from './controller.ts';
  import {hasAdminPermission} from './permissions.ts';
  import {cyprusLocal,cyprusInstant} from './social-plan-time.ts';
  import {readFanAdPlacement,readFanAdPlacements,readFanAdSources,fanAdSourceKey,fanAdStatus,type FanAdPlacement} from './fan-advertisements.ts';
  import {readFanAdDraft,fanAdvertisementHref,FAN_AD_IMAGE_INPUT_BYTES,type FanAdDraft,type FanAdCreative} from '../mobile/fan-advertisements.ts';
  import {readFanSocialMedia} from '../mobile/fan-social.ts';
  import type {PublicOrganization} from '../public/types.ts';
  import PublicImage from '../public/PublicImage.svelte';

  let {auth,organization,onDirty,onBusy}:{auth:AdminAuthController;organization:PublicOrganization;onDirty?:(value:boolean)=>void;onBusy?:(value:boolean)=>void}=$props();
  const base='/api/admin/marketing/fan-feed-placements';
  const canWrite=$derived($auth.status==='authenticated'&&!!$auth.session&&hasAdminPermission($auth.session.user.permissions,'marketing:write'));
  const canPublish=$derived(canWrite&&['manager','super_admin'].includes($auth.session?.user.role??''));
  const labels={sponsor:'Χορηγός',product:'Προϊόν καταστήματος',reel:'Επίσημο βίντεο'};
  type Form={source:string;starts:string;ends:string;every_n:number;priority:number};
  let items=$state<FanAdPlacement[]>([]),sources=$state<FanAdCreative[]>([]),selectedId=$state<string|null>(null),form=$state<Form|null>(null);
  let loading=$state(true),busy=$state(false),error=$state(''),notice=$state(''),imageError=$state(''),imageLoading=$state(false),confirm=$state<'publish'|'withdraw'|null>(null);
  let file=$state<File|null>(null),localImage=$state<string|null>(null),savedImage=$state<string|null>(null),clock=$state(Date.now());
  const abort=new AbortController();
  let alive=false,loadVersion=0;
  let mixDirty=$state(false),mixBusy=$state(false);
  const selected=$derived(items.find(item=>item.id===selectedId)??null);
  const source=$derived(sources.find(item=>fanAdSourceKey(item)===form?.source)??null);
  const dirty=$derived(!!form&&(!selected||!sameDraft(currentDraft(),selected.draft)||!!file));
  function sameDraft(a:FanAdDraft|null,b:FanAdDraft){return !!a&&a.source_kind===b.source_kind&&a.source_id===b.source_id&&Date.parse(a.starts_at)===Date.parse(b.starts_at)&&Date.parse(a.ends_at)===Date.parse(b.ends_at)&&a.every_n===b.every_n&&a.priority===b.priority;}
  function currentDraft():FanAdDraft|null{
    if(!form)return null;const item=sources.find(row=>fanAdSourceKey(row)===form!.source)??selected?.draft;
    const starts=cyprusInstant(form.starts),ends=cyprusInstant(form.ends);if(!item||!starts||!ends)return null;
    try{return readFanAdDraft({source_kind:item.source_kind,source_id:item.source_id,starts_at:starts,ends_at:ends,every_n:Number(form.every_n),priority:Number(form.priority)});}catch{return null;}
  }
  const valid=$derived(!!source&&!!currentDraft());
  $effect(()=>onDirty?.(dirty||mixDirty));
  $effect(()=>onBusy?.(busy||mixBusy));
  function path(suffix='',version?:number){return base+suffix+'?'+new URLSearchParams({organization_id:organization,...(version===undefined?{}:{version:String(version)})});}
  function denied(status:number){items=[];sources=[];selectedId=null;form=null;file=null;if(status===401)auth.invalidateSession();else void auth.bootstrap();}
  function message(status:number){return status===409?'Η διαφήμιση άλλαξε από άλλον διαχειριστή. Ανανέωσε πριν συνεχίσεις.':status===403?'Τα δικαιώματα διαχείρισης άλλαξαν.':status===404||status===422?'Η πηγή ή η έκδοση δεν είναι πλέον διαθέσιμη. Έλεγξε τις ημερομηνίες και ανανέωσε τον κατάλογο.':status===413?'Η εικόνα πρέπει να είναι έως 5 MiB.':status===429?'Η επεξεργασία εικόνων είναι απασχολημένη. Δοκίμασε ξανά σε λίγο.':'Η ενέργεια δεν επιβεβαιώθηκε από την υπηρεσία.';}
  async function response(suffix:string,method='GET',body?:unknown,version?:number){
    const multipart=body instanceof FormData;
    const result=await fetch(path(suffix,version),{method,credentials:'same-origin',cache:'no-store',signal:abort.signal,
      headers:{Accept:'application/json',...(method==='GET'?{}:{'X-Lefteria-Admin':'1'}),...(body===undefined||multipart?{}:{'Content-Type':'application/json'})},
      body:body===undefined?undefined:multipart?body:JSON.stringify(body)});
    if(abort.signal.aborted)throw Error('Cancelled');
    if(result.status===401||result.status===403)denied(result.status);
    if(!result.ok&&suffix.startsWith('/mix'))throw Object.assign(Error('Feed'),{status:result.status});
    if(!result.ok)throw Error(message(result.status));return result.json();
  }
  async function load(){
    const ticket=++loadVersion;loading=true;error='';
    try{const [records,creatives]=await Promise.all([response(''),response('/sources')]);const rows=readFanAdPlacements(records,organization),options=readFanAdSources(creatives,organization);
      if(alive&&ticket===loadVersion){items=rows;sources=options;selectedId=null;form=null;file=null;confirm=null;}}
    catch(cause){if(alive&&ticket===loadVersion){items=[];sources=[];error=cause instanceof Error?cause.message:'Δεν φορτώθηκαν οι διαφημίσεις.';}}
    finally{if(alive&&ticket===loadVersion)loading=false;}
  }
  function refresh(){if(busy||dirty&&!window.confirm('Να απορριφθούν οι μη αποθηκευμένες αλλαγές και να φορτωθούν οι τελευταίες εκδόσεις;'))return;notice='';void load();}
  function fill(row:FanAdPlacement){selectedId=row.id;form={source:fanAdSourceKey(row.draft),starts:cyprusLocal(new Date(row.draft.starts_at)),ends:cyprusLocal(new Date(row.draft.ends_at)),every_n:row.draft.every_n,priority:row.draft.priority};file=null;confirm=null;}
  function select(row:FanAdPlacement){if(busy||dirty&&!window.confirm('Να απορριφθούν οι μη αποθηκευμένες αλλαγές της διαφήμισης;'))return;fill(row);notice='';error='';}
  function create(){
    if(!canWrite||busy||!sources.length||items.length>=100||dirty&&!window.confirm('Να απορριφθούν οι μη αποθηκευμένες αλλαγές της διαφήμισης;'))return;
    selectedId=crypto.randomUUID();form={source:fanAdSourceKey(sources[0]),starts:cyprusLocal(new Date()),ends:cyprusLocal(new Date(Date.now()+7*86400000)),every_n:5,priority:0};file=null;confirm=null;notice='';error='';
  }
  function unchangedPublication(row:FanAdPlacement,previous:FanAdPlacement|null){return previous?.published?row.published!==null&&sameDraft(row.published,previous.published)&&row.published_revision===previous.published_revision&&row.published_has_image===previous.published_has_image:row.published===null;}
  function accept(raw:unknown,id:string,revision:number,verify:(row:FanAdPlacement)=>boolean){
    const row=readFanAdPlacement(raw,organization);if(row.id!==id||row.revision<=revision||!verify(row))throw Error('Η νέα έκδοση δεν επιβεβαιώθηκε.');
    if(alive){items=items.some(item=>item.id===id)?items.map(item=>item.id===id?row:item):[row,...items];fill(row);}return row;
  }
  async function save(){
    if(!canWrite||busy||!valid||!selectedId||file)return;const draft=currentDraft();if(!draft)return;
    const id=selectedId,previous=selected,revision=selected?.revision??0;busy=true;error='';notice='';
    try{const raw=await response('/'+id,'PUT',{expected_revision:revision,draft});accept(raw,id,revision,row=>sameDraft(row.draft,draft)&&unchangedPublication(row,previous));
      if(alive)notice='Το ιδιωτικό πρόχειρο αποθηκεύτηκε. Χρειάζεται ξεχωριστή έγκριση για να εμφανιστεί στη ροή.';}
    catch(cause){if(alive)error=cause instanceof Error?cause.message:'Η αποθήκευση δεν ολοκληρώθηκε.';}finally{if(alive)busy=false;}
  }
  async function publish(publishNext:boolean){
    if(!canPublish||busy||dirty||!selected||publishNext&&!source)return;const previous=selected,id=selected.id,revision=selected.revision;busy=true;error='';notice='';
    try{const raw=await response('/'+id+'/publication','POST',{expected_revision:revision,publish:publishNext});accept(raw,id,revision,row=>sameDraft(row.draft,previous.draft)&&(publishNext?
      row.published!==null&&sameDraft(row.published,previous.draft)&&row.published_revision===row.revision&&row.published_has_image===previous.draft_has_image:row.published===null));
      if(alive)notice=publishNext?'Η δημοσίευση επιβεβαιώθηκε. Θα εμφανίζεται μέσα στο επιλεγμένο χρονικό διάστημα.':'Η διαφήμιση αποσύρθηκε. Οι ανοιχτές ροές ενημερώνονται το αργότερο σε 30 δευτερόλεπτα.';}
    catch(cause){if(alive)error=cause instanceof Error?cause.message:'Η δημοσίευση δεν ολοκληρώθηκε.';}finally{if(alive){busy=false;confirm=null;}}
  }
  function chooseFile(event:Event){
    const input=event.currentTarget as HTMLInputElement,next=input.files?.[0]??null;input.value='';imageError='';
    if(!next)return;if(!['image/jpeg','image/png','image/webp'].includes(next.type)||next.size<1||next.size>FAN_AD_IMAGE_INPUT_BYTES){imageError='Επίλεξε εικόνα JPG, PNG ή WebP έως 5 MiB.';return;}file=next;
  }
  async function image(remove=false){
    if(!canWrite||busy||!selected||(!remove&&!file)||!sameDraft(currentDraft(),selected.draft))return;
    if(remove&&(!selected.draft_has_image||dirty||!window.confirm('Να αφαιρεθεί η εικόνα από το ιδιωτικό πρόχειρο της διαφήμισης;')))return;
    confirm=null;
    const previous=selected,id=selected.id,revision=selected.revision;busy=true;error='';notice='';
    try{let payload:FormData|undefined;if(!remove&&file){payload=new FormData();payload.append('file',file,file.name);}
      const raw=await response('/'+id+'/image',remove?'DELETE':'POST',payload,revision);accept(raw,id,revision,row=>row.draft_has_image===!remove&&sameDraft(row.draft,previous.draft)&&unchangedPublication(row,previous));
      if(alive)notice=remove?'Η εικόνα αφαιρέθηκε από το πρόχειρο. Δημοσίευσε για να αλλάξει και η ενεργή διαφήμιση.':'Η εικόνα ελέγχθηκε και αποθηκεύτηκε στο ιδιωτικό πρόχειρο. Δημοσίευσε για να εμφανιστεί στη ροή.';}
    catch(cause){if(alive)error=cause instanceof Error?cause.message:'Η μεταφόρτωση δεν ολοκληρώθηκε.';}finally{if(alive)busy=false;}
  }
  $effect(()=>{const chosen=file;if(!chosen){localImage=null;return;}const url=URL.createObjectURL(chosen);localImage=url;return()=>URL.revokeObjectURL(url);});
  $effect(()=>{
    const row=selected;savedImage=null;imageError='';imageLoading=false;if(!row?.draft_has_image)return;
    const request=new AbortController();let objectUrl:string|null=null;imageLoading=true;
    void(async()=>{try{const result=await fetch(path('/'+row.id+'/image',row.revision),{credentials:'same-origin',cache:'no-store',signal:request.signal});
      if(result.status===401||result.status===403){denied(result.status);throw Error('Η προεπισκόπηση δεν είναι διαθέσιμη.');}
      if(!result.ok)throw Error('Η εικόνα άλλαξε ή δεν είναι διαθέσιμη. Ανανέωσε τον κατάλογο.');
      const blob=await readFanSocialMedia(result,'image');if(!request.signal.aborted){objectUrl=URL.createObjectURL(blob);savedImage=objectUrl;}}
      catch(cause){if(!request.signal.aborted)imageError=cause instanceof Error?cause.message:'Δεν φορτώθηκε η εικόνα.';}finally{if(!request.signal.aborted)imageLoading=false;}})();
    return()=>{request.abort();if(objectUrl)URL.revokeObjectURL(objectUrl);};
  });
  const when=(value:string)=>new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'}).format(new Date(value));
  onMount(()=>{alive=true;void load();const timer=setInterval(()=>clock=Date.now(),30000);return()=>{alive=false;loadVersion++;abort.abort();clearInterval(timer);onDirty?.(false);onBusy?.(false);};});
</script>

<AdminFanFeedMix {organization} {canWrite} {canPublish} {response}
  onDirty={value=>mixDirty=value} onBusy={value=>mixBusy=value}/>
<section class="fan-ads" data-testid="admin-fan-advertisements" id="fan-advertisements">
  <header class="ads-header"><div><span class="admin-eyebrow">ΣΤΗ ΡΟΗ ΤΗΣ ΚΕΡΚΙΔΑΣ</span><h2>Διαφημίσεις φιλάθλων</h2><p>Διάλεξε εγκεκριμένο περιεχόμενο, πρόσθεσε τη δική σου εικόνα και όρισε πότε θα το βλέπει η κοινότητα.</p></div><div class="ads-actions"><button class="admin-secondary" disabled={loading||busy} onclick={refresh}>Ανανέωση διαφημίσεων</button>{#if canWrite}<button class="admin-primary" disabled={loading||busy||!sources.length||items.length>=100} onclick={create}>＋ Νέα διαφήμιση</button>{/if}</div></header>
  {#if error}<p class="ad-message" role="alert">{error}</p>{/if}{#if notice}<p class="ad-message" role="status">{notice}</p>{/if}
  {#if loading}<p role="status">Φόρτωση διαφημίσεων και εγκεκριμένων πηγών…</p>{:else}
    {#if !sources.length&&!error}<p class="ad-message">Δεν υπάρχει ακόμη διαθέσιμη πηγή. Δημοσίευσε έναν χορηγό, ένα επίσημο βίντεο ή πρόσθεσε διαθέσιμο προϊόν στον κατάλογο.</p>{/if}
    <div class="ads-grid"><aside class="admin-panel ads-list" aria-label="Διαφημίσεις οργανισμού"><h3>Ο κατάλογός σου</h3>
      {#if !items.length}<p class="admin-muted">Δεν έχει δημιουργηθεί διαφήμιση για αυτόν τον οργανισμό.</p>{/if}
      {#each items as item(item.id)}<button class:selected={item.id===selectedId} aria-current={item.id===selectedId?'true':undefined} disabled={busy} onclick={()=>select(item)}><span>{labels[item.draft.source_kind]}</span><strong>{item.draft_creative?.title??'Μη διαθέσιμη πηγή'}</strong><small>{fanAdStatus(item,clock)} · Έκδοση {item.revision}</small></button>{/each}
    </aside>
    <div class="ads-workspace">{#if form&&selectedId}<section class="admin-panel ad-editor"><header><span class="admin-eyebrow">{selected?'ΕΚΔΟΣΗ '+selected.revision:'ΝΕΟ ΙΔΙΩΤΙΚΟ ΠΡΟΧΕΙΡΟ'}</span><h3>{source?.title??'Ρύθμιση διαφήμισης'}</h3></header>
      <form onsubmit={event=>{event.preventDefault();void save();}}>
        <ChoiceSearch title="Εγκεκριμένο περιεχόμενο">
          <label>Εγκεκριμένο περιεχόμενο<select aria-label="Εγκεκριμένο περιεχόμενο διαφήμισης" bind:value={form.source} disabled={!canWrite||busy}>{#if !source}<option value={form.source}>Η προηγούμενη πηγή δεν είναι πλέον διαθέσιμη</option>{/if}{#each sources as item(fanAdSourceKey(item))}<option value={fanAdSourceKey(item)}>{labels[item.source_kind]} · {item.title}</option>{/each}</select></label>
        </ChoiceSearch>
        <div class="ad-fields"><label>Έναρξη · ώρα Κύπρου<input type="datetime-local" aria-label="Έναρξη διαφήμισης ώρα Κύπρου" required bind:value={form.starts} disabled={!canWrite||busy}/></label><label>Λήξη · ώρα Κύπρου<input type="datetime-local" aria-label="Λήξη διαφήμισης ώρα Κύπρου" required bind:value={form.ends} disabled={!canWrite||busy}/></label></div>
        <div class="ad-fields"><label>Ελάχιστες δημοσιεύσεις πριν επανεμφανιστεί<input type="number" aria-label="Συχνότητα διαφήμισης" min="3" max="20" step="1" required bind:value={form.every_n} disabled={!canWrite||busy}/></label><label>Προτεραιότητα · 0–100<input type="number" aria-label="Προτεραιότητα διαφήμισης" min="0" max="100" step="1" required bind:value={form.priority} disabled={!canWrite||busy}/></label></div>
        <p class="admin-muted">Οι διαφημίσεις εναλλάσσονται, με τουλάχιστον 3 δημοσιεύσεις ανάμεσά τους. Η προτεραιότητα καθορίζει ποια ξεκινά πρώτη όταν περισσότερες είναι έτοιμες. Η λήξη είναι αυτόματη, έως 366 ημέρες από την έναρξη.</p>
        {#if !valid}<p class="ad-message" role="status">Έλεγξε την εγκεκριμένη πηγή, τη διάρκεια και τις ώρες Κύπρου. Ώρες που επαναλαμβάνονται ή παραλείπονται στην αλλαγή θερινής ώρας δεν γίνονται δεκτές.</p>{/if}
        {#if canWrite}<button type="submit" class="admin-primary" disabled={busy||!valid||!dirty||!!file}>Αποθήκευση προχείρου διαφήμισης</button>{/if}
      </form>
      <section class="ad-image-editor"><h4>Η εικόνα της διαφήμισης</h4><p class="admin-muted">Χρησιμοποίησε την εικόνα της πηγής ή ανέβασε JPG, PNG ή WebP έως 5 MiB. Η εικόνα διατηρεί τις αναλογίες της και δημοσιεύεται μόνο με έγκριση.</p>
        <ImageResolutionHint kind="fan-ad"/>
        {#if !selected}<p class="admin-muted">Αποθήκευσε πρώτα το πρόχειρο για να προσθέσεις εικόνα.</p>{:else if canWrite}<label class="upload-label">Επιλογή εικόνας διαφήμισης<input type="file" aria-label="Εικόνα διαφήμισης" accept="image/jpeg,image/png,image/webp" disabled={busy||!sameDraft(currentDraft(),selected.draft)} onchange={chooseFile}/></label>{/if}
        {#if file}<p class="file-name">{file.name} · {(file.size/1024/1024).toFixed(2)} MiB</p><div class="ads-actions"><button class="admin-primary" disabled={busy} onclick={()=>void image()}>Μεταφόρτωση εικόνας</button><button class="admin-secondary" disabled={busy} onclick={()=>file=null}>Ακύρωση επιλογής εικόνας</button></div>{/if}
        {#if imageLoading}<p role="status">Φόρτωση αποθηκευμένης εικόνας…</p>{/if}{#if imageError}<p class="ad-message" role="alert">{imageError}</p>{/if}
      </section>
      {#if selected}<section class="ad-publication"><h4>Έγκριση & προβολή</h4>{#if selected.published}<p><strong>{fanAdStatus(selected,clock)}</strong> · {when(selected.published.starts_at)} — {when(selected.published.ends_at)}</p><p class="admin-muted">Η ενεργή έκδοση παραμένει όπως εγκρίθηκε μέχρι νέα δημοσίευση ή απόσυρση.</p>{:else}<p class="admin-muted">Το πρόχειρο είναι ιδιωτικό. Δεν εμφανίζεται στη ροή.</p>{/if}
        <div class="ads-actions">
          {#if canPublish}
            <button type="button" class="admin-primary" disabled={busy||dirty||!source||Date.parse(selected.draft.ends_at)<=clock} onclick={()=>confirm='publish'}>Έγκριση διαφήμισης</button>
          {:else}<p class="admin-muted">Η δημοσίευση και η απόσυρση εγκρίνονται από Manager.</p>{/if}
          {#if (canWrite&&selected.draft_has_image)||(canPublish&&selected.published)}
            <RecordActions label={'Ενέργειες διαφήμισης · '+(source?.title??'έκδοση '+selected.revision)}
              context={JSON.stringify([$auth.session?.user.id,organization,selected.id,selected.revision,canWrite,canPublish,dirty])} disabled={busy||dirty}>
              {#snippet more()}
                {#if canWrite&&selected?.draft_has_image}
                  <button type="button" data-danger disabled={busy||dirty} onclick={()=>void image(true)}>Αφαίρεση εικόνας προχείρου</button>
                {/if}
                {#if canPublish&&selected?.published}
                  <button type="button" data-danger disabled={busy||dirty} onclick={()=>confirm='withdraw'}>Απόσυρση διαφήμισης</button>
                {/if}
              {/snippet}
            </RecordActions>
          {/if}
        </div>
        {#if confirm}<div class="ad-confirm" role="alert"><strong>{confirm==='publish'?'Να δημοσιευτεί αυτή η έκδοση της διαφήμισης;':'Να αποσυρθεί η διαφήμιση από τη ροή;'}</strong><p>{confirm==='publish'?'Το εγκεκριμένο περιεχόμενο και η αποθηκευμένη εικόνα θα εμφανίζονται μέσα στο επιλεγμένο διάστημα.':'Το ιδιωτικό πρόχειρο διατηρείται. Οι ανοιχτές ροές ενημερώνονται σε έως 30 δευτερόλεπτα.'}</p><div class="ads-actions"><button class="admin-primary" disabled={busy} onclick={()=>void publish(confirm==='publish')}>Επιβεβαίωση {confirm==='publish'?'δημοσίευσης':'απόσυρσης'}</button><button class="admin-secondary" disabled={busy} onclick={()=>confirm=null}>Ακύρωση</button></div></div>{/if}
      </section>{/if}
    </section>{:else}<div class="admin-panel ad-empty"><h3>Μια θέση στην κερκίδα</h3><p>Επίλεξε μια διαφήμιση για αλλαγές ή δημιούργησε μια νέα για τις επίσημες συνεργασίες και δράσεις του συλλόγου.</p></div>{/if}
    {#if source}<aside class="ad-preview" aria-label="Προεπισκόπηση διαφήμισης"><span class="admin-eyebrow">ΠΡΟΕΠΙΣΚΟΠΗΣΗ ΠΡΟΧΕΙΡΟΥ</span><article><div class="creative-image">{#if localImage||savedImage}<img src={localImage??savedImage??''} alt={source.title}/>{:else if source.image_url}<PublicImage src={source.image_url} alt={source.title}/>{:else}<span>{source.source_kind==='reel'?'Επίσημο βίντεο':'Χωρίς φωτογραφία'}</span>{/if}</div><div class="creative-caption"><small>ΔΙΑΦΗΜΙΣΗ · {organization==='lefteria_fc'?'ΛΕΥΤΕΡΙΑ FC':'ΑΚΑΔΗΜΙΑ ΛΕΥΤΕΡΙΑΣ'}</small><h3>{source.title}</h3>{#if source.summary}<p>{source.summary}</p>{/if}<a href={fanAdvertisementHref(source)} target="_blank" rel="noopener noreferrer">{source.source_kind==='product'?'Στο επίσημο κατάστημα':source.source_kind==='reel'?'Δες το βίντεο':'Περισσότερα'} ↗</a></div></article>{#if source.media_url}<a class="video-preview" href={source.media_url} target="_blank" rel="noopener noreferrer">Προβολή εγκεκριμένου βίντεο ↗</a>{/if}</aside>{/if}
    </div></div>
  {/if}
</section>

<style>
  .ad-publication .ads-actions{justify-content:space-between;align-items:center}
  .fan-ads{margin-top:40px;padding-top:24px;border-top:2px solid var(--lf-accent);color:var(--lf-text);scroll-margin-top:24px}.ads-header{display:flex;justify-content:space-between;align-items:flex-start;gap:24px;flex-wrap:wrap;margin-bottom:24px}.ads-header h2{font:800 36px/1.1 var(--lf-heading);margin:8px 0 12px}.ads-header p{max-width:48rem;font-size:13px;line-height:1.6;color:var(--lf-muted);margin:0}.ads-actions{display:flex;gap:8px;flex-wrap:wrap;align-items:center}.ads-grid{display:grid;grid-template-columns:minmax(200px,280px) minmax(0,1fr);gap:20px;align-items:start}.ads-list{display:grid;gap:8px;position:sticky;top:24px;max-height:80dvh;overflow:auto}.ads-list h3,.ad-editor h3,.ad-empty h3{font:700 26px/1.1 var(--lf-heading);margin:0 0 12px}.ads-list>button{display:grid;gap:5px;width:100%;text-align:left;padding:14px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-bg);color:var(--lf-text);font:inherit;cursor:pointer}.ads-list>button.selected{border-color:var(--lf-accent);background:var(--lf-accent-wash)}.ads-list strong{font-size:13px;overflow-wrap:anywhere}.ads-list span,.ads-list small{font-size:10px;color:var(--lf-muted)}.ads-list span{color:var(--lf-accent)}.ads-workspace{display:grid;grid-template-columns:minmax(0,1fr);gap:20px}.ad-editor form{display:grid;gap:16px;margin-top:20px}.ad-fields{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px}.ad-editor label{display:grid;gap:8px;min-width:0;font-size:12px}.ad-editor input,.ad-editor select{min-width:0;width:100%;min-height:44px;background:var(--lf-bg);color:var(--lf-text);border:1px solid var(--lf-line);border-radius:var(--lf-radius);padding:10px;font:inherit}.ad-editor input:focus-visible,.ad-editor select:focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}.ad-editor form>.admin-primary{justify-self:start}.ad-editor .admin-muted{font-size:12px;line-height:1.6;margin:0}.ad-image-editor,.ad-publication{margin-top:24px;padding-top:20px;border-top:1px solid var(--lf-line)}.ad-editor h4{font:700 21px/1.2 var(--lf-heading);margin:0 0 12px}.ad-image-editor .upload-label{margin:16px 0}.ad-publication>p{font-size:12px;line-height:1.6}.ad-publication .ads-actions{margin-top:16px}.file-name{font-size:11px;overflow-wrap:anywhere;color:var(--lf-muted)}.ad-message,.ad-confirm{padding:14px;border:1px solid var(--lf-brand-edge);border-radius:var(--lf-radius);background:var(--lf-accent-wash);font-size:12px;line-height:1.6;margin:12px 0}.ad-confirm{margin-top:16px}.ad-confirm p{margin:8px 0}.ad-empty p{font-size:13px;line-height:1.6;color:var(--lf-muted)}.ad-preview{max-width:420px;width:100%}.ad-preview>article{margin-top:12px;border:1px solid var(--lf-line);border-radius:12px;overflow:hidden;background:var(--lf-surface)}.creative-image{display:grid;place-items:center;min-height:160px;background:var(--lf-bg);color:var(--lf-muted);font-size:12px}.creative-image img,.creative-image :global(img){display:block;width:100%;max-height:460px;object-fit:contain}.creative-caption{padding:20px}.creative-caption small{font-size:9px;color:var(--lf-accent);letter-spacing:.06em}.creative-caption h3{font:800 30px/1.1 var(--lf-heading);margin:12px 0;overflow-wrap:anywhere}.creative-caption p{font-size:12px;line-height:1.6;color:var(--lf-muted);white-space:pre-wrap;overflow-wrap:anywhere;max-height:10rem;overflow:auto}.creative-caption a,.video-preview{display:block;min-height:44px;align-content:center;font-size:12px;font-weight:700;color:var(--lf-accent)}.video-preview{margin-top:8px}.ad-editor button,.ads-header button{min-height:44px}button:disabled,input:disabled,select:disabled{opacity:.55}
  @media(min-width:1500px){.ads-workspace{grid-template-columns:minmax(0,1fr) 300px}.ad-preview{position:sticky;top:24px}.creative-caption{padding:16px}}
  @media(max-width:900px){.ads-grid{grid-template-columns:1fr}.ads-list{position:static;max-height:280px}.ads-header h2{font-size:30px}}
  @media(max-width:520px){.ad-fields{grid-template-columns:1fr}.ads-header{gap:16px}.ad-editor select{max-width:100%}.creative-caption{padding:16px}.ad-preview{max-width:none}}
</style>
