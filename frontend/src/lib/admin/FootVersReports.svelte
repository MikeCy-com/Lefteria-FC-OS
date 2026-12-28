<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client';
  import type {components} from '../api/schema';
  import {fanSocialId,readFanSocialPost,type FanSocialPost} from '../mobile/fan-social';
  import type {AdminAuthController} from './controller';
  import AdminFanContentMedia from './AdminFanContentMedia.svelte';

  type Item=components['schemas']['FootVersReportItem'];
  type Row=Omit<Item,'post'> & {post:FanSocialPost};
  let {auth,onDenied}:{auth:AdminAuthController;onDenied:()=>void}=$props();
  const api=createApiClient({baseUrl:typeof window==='undefined'?'':window.location.origin});
  const scope=new AbortController();
  const options=()=>({
    redirect:'error' as const,cache:'no-store' as const,credentials:'same-origin' as const,
    headers:{'X-Lefteria-Admin':'1'},signal:AbortSignal.any([scope.signal,AbortSignal.timeout(15000)])
  });
  const query={organization_id:'lefteria_fc'};
  const labels=new Map([
    ['child_safety','Ασφάλεια παιδιού'],['violence','Βία ή απειλές'],['harassment','Παρενόχληση'],
    ['hate','Ρητορική μίσους'],['sexual','Σεξουαλικό περιεχόμενο'],['spam','Ανεπιθύμητο περιεχόμενο']
  ]);
  const time=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'short',timeZone:'Asia/Nicosia'});
  let rows=$state<Row[]>([]),offset=$state(0),next=$state<number|null>(null);
  let busy=$state(false),error=$state(''),notice=$state(''),preview=$state('');

  function denied(status:number){
    if(scope.signal.aborted)return;
    scope.abort();rows=[];preview='';next=null;
    onDenied();
    if(status===401)auth.invalidateSession();else void auth.bootstrap();
  }

  function result<T>(r:{data?:T;response:Response}):T{
    if(scope.signal.aborted)throw Error();
    if(r.response.status===401 || r.response.status===403)denied(r.response.status);
    if(!r.response.ok || !r.data)throw new Error(String(r.response.status));
    return r.data;
  }

  function readRow(item:Item):Row{
    const post=readFanSocialPost(item.post,true);
    if(post.is_story || post.state!=='published' || post.audience==='private' ||
       !fanSocialId(item.batch) || !Number.isFinite(Date.parse(item.first_at)) ||
       !Array.isArray(item.reasons) || !item.reasons.length || item.reasons.length>labels.size ||
       new Set(item.reasons.map(r=>r.reason)).size!==item.reasons.length ||
       item.reasons.some(r=>!labels.has(r.reason)||typeof r.count!=='number'||!Number.isSafeInteger(r.count)||r.count<1))throw Error();
    return {...item,post};
  }

  async function load(start=0,confirmation=''){
    if(busy || scope.signal.aborted)return;
    busy=true;error='';notice=confirmation;rows=[];preview='';next=null;
    try{
      const data=result(await api.GET('/api/admin/footvers/moderation/reports',{
        ...options(),params:{query:{...query,offset:start}}
      }));
      if(!Array.isArray(data.items)||data.items.length>20||
         (data.next_offset!==null && data.next_offset!==start+20))throw Error();
      const page=data.items.map(readRow);
      if(new Set(page.map(row=>row.post.id)).size!==page.length)throw Error();
      rows=page;next=data.next_offset;offset=start;
    }catch{
      error='Δεν ήταν δυνατή η φόρτωση των αναφορών. Δοκίμασε ξανά.';
    }finally{busy=false;}
  }

  async function decide(row:Row,remove:boolean){
    if(busy || scope.signal.aborted || !rows.includes(row))return;
    if(!confirm(remove?'Να αφαιρεθεί η ανάρτηση από τη ροή;':
      'Να κλείσουν οι συγκεκριμένες αναφορές χωρίς να αφαιρεθεί η ανάρτηση;'))return;
    const params={query,path:{postId:row.post.id}};
    const expected_version=row.post.revision;
    busy=true;error='';notice='';
    try{
      if(remove){
        // Keep the OS moderation decision and all its publication checks.
        const post=readFanSocialPost(result(await api.POST('/api/admin/footvers/moderation/posts/{postId}/review',{
          ...options(),params,body:{expected_version,approve:false}
        })),true);
        if(post.id!==row.post.id || post.state!=='rejected' || post.revision<=expected_version)throw Error();
      }else{
        const receipt=result(await api.POST('/api/admin/footvers/moderation/reports/{postId}/dismiss',{
          ...options(),params,body:{expected_version,batch:row.batch}
        }));
        if(receipt.accepted!==true)throw Error();
      }
    }catch(cause){
      // Never reuse a possibly superseded batch after an ambiguous response.
      rows=[];next=null;preview='';
      error=cause instanceof Error && ['404','409'].includes(cause.message)
        ?'Η ανάρτηση ή οι αναφορές άλλαξαν. Ανανέωσε τη λίστα πριν αποφασίσεις.'
        :'Η απόφαση δεν επιβεβαιώθηκε. Ανανέωσε τη λίστα πριν συνεχίσεις.';
      return;
    }finally{busy=false;}
    await load(0,remove?'Η ανάρτηση αφαιρέθηκε.':'Οι αναφορές έκλεισαν. Η ανάρτηση παραμένει στη ροή.');
  }

  onMount(()=>{void load();return ()=>scope.abort();});
</script>

<section aria-busy={busy}>
  <header>
    <h2>Αναφορές φιλάθλων</h2>
    <button class="admin-secondary" disabled={busy} onclick={()=>void load()}>Ανανέωση αναφορών</button>
  </header>
  <p>Πρώτα εμφανίζονται θέματα ασφάλειας παιδιών. Κάθε απόφαση αφορά τη συγκεκριμένη έκδοση της ανάρτησης.</p>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if notice}<p class="admin-success" role="status">{notice}</p>{/if}
  {#if busy}<p role="status">Ενημέρωση αναφορών…</p>
  {:else if !error && !rows.length}
    <p>{offset?'Δεν υπάρχουν άλλες αναφορές σε αυτή τη σελίδα.':'Δεν υπάρχουν ανοιχτές αναφορές αναρτήσεων.'}</p>
  {/if}
  {#each rows as row (row.batch)}
    {@const post=row.post}
    <article>
      <header>
        <h3>{post.author.display_name}</h3>
        <small>Πρώτη αναφορά · {time.format(new Date(row.first_at))}</small>
      </header>
      <ul aria-label="Λόγοι αναφοράς">
        {#each row.reasons as reason}
          <li class:urgent={reason.reason==='child_safety'}>{labels.get(reason.reason)} · {reason.count}</li>
        {/each}
      </ul>
      {#if post.body}<p class="body" dir="auto">{post.body}</p>{/if}
      {#if post.images.length || post.video}
        <button class="admin-secondary" disabled={busy} aria-expanded={preview===row.batch}
          onclick={()=>preview=preview===row.batch?'':row.batch}>
          {preview===row.batch?'Κλείσιμο προεπισκόπησης':'Έλεγχος πολυμέσων'}
        </button>
        {#if preview===row.batch}<AdminFanContentMedia {post} footVers onDenied={denied}/>{/if}
      {/if}
      <footer>
        <button class="admin-secondary" disabled={busy} onclick={()=>void decide(row,false)}>Κλείσιμο χωρίς αφαίρεση</button>
        <button class="admin-secondary remove" disabled={busy} onclick={()=>void decide(row,true)}>Αφαίρεση ανάρτησης</button>
      </footer>
    </article>
  {/each}
  <nav aria-label="Σελίδες αναφορών">
    {#if offset>0}<button class="admin-secondary" disabled={busy} onclick={()=>void load(offset-20)}>Προηγούμενες</button>{/if}
    {#if next!==null}<button class="admin-secondary" disabled={busy} onclick={()=>void load(next??0)}>Επόμενες</button>{/if}
  </nav>
</section>

<style>
  section{display:grid;gap:1rem;min-width:0;overflow-wrap:anywhere}
  header,footer,nav,ul{display:flex;align-items:center;gap:.75rem;flex-wrap:wrap}
  header{justify-content:space-between}
  h2,h3,p,ul{margin:0}
  article{display:grid;gap:1rem;min-width:0;justify-items:start;padding:1rem;border:1px solid var(--admin-line);border-radius:var(--lf-radius)}
  article header,footer{width:100%}
  footer{border-top:1px solid var(--admin-line);padding-top:1rem}
  ul{padding:0;list-style:none}
  li{padding:.35rem .65rem;border:1px solid var(--admin-line);border-radius:var(--lf-radius);font-weight:600}
  .body{white-space:pre-wrap;max-width:100%;line-height:1.55}
  button{white-space:normal;min-height:44px}
  .urgent,.remove{color:var(--admin-error-ink);border-color:currentColor}
</style>
