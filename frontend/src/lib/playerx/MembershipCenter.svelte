<script lang="ts">
  import {onDestroy,untrack} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {components} from '../api/schema';
  import type {Subscription} from './access.ts';
  import {euro,stamp,messages,intent,readCenter,type Center} from './membership.ts';

  let {session,code,receipt,onExpired,onRefresh,handling=$bindable(false)}:{
    session:string;code:string;receipt:Subscription;onExpired:()=>void;onRefresh:()=>void;handling?:boolean;
  }=$props();
  type Command=components['schemas']['PlayerXMemberCommand'];
  const path='/api/playerx/subscription/center';
  const lifetime=new AbortController();
  let center=$state<Center|null>(null),busy=$state(false),open=$state(false);
  let consent=$state(''),withdraw=$state(''),error=$state('');
  let refreshNeeded=false;
  const unread=$derived(center?.notices.filter(n=>!n.seen).length??0);
  const plan=$derived(receipt.status==='none'&&!center?.request&&center?.offer?.price_cents===receipt.monthly_price_cents?center?.offer:null);

  $effect(()=>{handling=!!(plan||center?.request||center?.needs_review);});
  onDestroy(()=>{lifetime.abort();handling=false;});
  $effect(()=>{
    // Reuse the school's visible-tab receipt refresh. Never poll in another timer.
    if(receipt&&code)untrack(()=>{void sync();});
  });

  async function sync(body?:Command){
    if(busy){if(!body)refreshNeeded=true;return;}
    busy=true;error='';
    if(body){consent='';withdraw='';}
    const options={credentials:'omit' as const,cache:'no-store' as const,redirect:'error' as const,
      headers:{Authorization:'Bearer '+session},signal:AbortSignal.any([lifetime.signal,AbortSignal.timeout(15000)])};
    try{
      const api=createApiClient({baseUrl:location.origin});
      const {response,data}=body?await api.POST(path,{...options,body}):await api.GET(path,options);
      if(lifetime.signal.aborted)return;
      if(response.status===401||response.status===403){center=null;onExpired();return;}
      const next=response.ok?readCenter(data,code):null;
      if(!next){
        if(response.status===409)error='Τα στοιχεία άλλαξαν. Ανανέωσε την κατάσταση και έλεγξε ξανά την τιμή.';
        throw Error();
      }
      if(!next.offer||intent(next.offer)!==consent||next.request)consent='';
      if(!next.request||withdraw!==next.request.id+'/'+next.request.revision)withdraw='';
      center=next;
    }catch{
      if(lifetime.signal.aborted)return;
      center=null;consent=withdraw='';
      error||=body?'Δεν επιβεβαιώθηκε η ενέργεια. Ανανέωσε την κατάσταση πριν δοκιμάσεις ξανά.':
        'Δεν φορτώθηκαν οι ειδοποιήσεις και τα αιτήματά σου.';
    }finally{
      if(!lifetime.signal.aborted){
        busy=false;
        if(refreshNeeded){refreshNeeded=false;void sync();}
      }
    }
  }

  function submit(){
    if(!plan||consent!==intent(plan)||busy)return;
    void sync({action:'request',id:crypto.randomUUID(),offer_id:plan.id,version:plan.version,price_cents:plan.price_cents,consent:true});
  }
</script>

<section class="membership" aria-label="Συνδρομή και ειδοποιήσεις" aria-busy={busy}>
  <div class="top">
    <button class="inbox" aria-expanded={open} onclick={()=>open=!open}>
      <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true">
        <path d="M5 10a7 7 0 0 1 14 0v4l2 3H3l2-3zM10 20a2 2 0 0 0 4 0"/>
      </svg>
      Ειδοποιήσεις
      {#if unread}<b aria-label={unread+(unread===1?' αδιάβαστη':' αδιάβαστες')}>{unread}</b>{/if}
    </button>
    <button class="plain" disabled={busy} onclick={onRefresh}>Ανανέωση</button>
  </div>
  {#if error}<p role="alert">{error}</p>{:else if !center}<p role="status">Έλεγχος συνδρομής…</p>{/if}
  {#if open&&center}
    <div class="card">
      <div class="top"><strong>Τελευταίες ενημερώσεις</strong>
        {#if unread}<button disabled={busy} onclick={()=>void sync({action:'seen',through:center?.notices[0].id})}>Όλες αναγνωσμένες</button>{/if}
      </div>
      <ol>
        {#each center.notices as item (item.id)}
          <li class:fresh={!item.seen}>
            <time datetime={item.occurred_at}>{!item.seen?'Νέα · ':''}{stamp(item.occurred_at)}</time>
            <p>{messages[item.kind]}</p>
          </li>
        {:else}<li>Δεν υπάρχουν ειδοποιήσεις ακόμη.</li>{/each}
      </ol>
    </div>
  {/if}
  {#if center?.request}
    {@const request=center.request}
    {@const key=request.id+'/'+request.revision}
    <div class="card">
      <div class="top"><strong>{request.label}</strong><strong>{euro(request.price_cents)} / 30 ημέρες</strong></div>
      <p role="status">{messages[request.state]}</p>
      <small>Αίτημα · {stamp(request.created_at)}</small>
      {#if !request.current_offer}<p>Οι όροι ή η κατάσταση της συνδρομής άλλαξαν. Το αρχικό αίτημα δεν ενημερώνεται αυτόματα.</p>{/if}
      {#if withdraw===key}
        <p>Θέλεις να αποσύρεις το αίτημα; Η απόσυρση αφορά μόνο το αίτημα προς τη γραμματεία.</p>
        <div class="actions">
          <button type="button" class="primary" disabled={busy} onclick={()=>void sync({action:'withdraw',id:request.id,version:request.revision})}>Απόσυρση αιτήματος</button>
          <button class="plain" disabled={busy} onclick={()=>withdraw=''}>Διατήρηση αιτήματος</button>
        </div>
      {:else}
        <button disabled={busy} onclick={()=>withdraw=key}>Απόσυρση αιτήματος</button>
      {/if}
    </div>
  {:else if plan}
    {@const selected=plan}
    <div class="card offer">
      <small>Πρόγραμμα μαθητή · 30 ημέρες</small>
      <div class="top"><h2>{selected.label}</h2><strong>{euro(selected.price_cents)}</strong></div>
      <p>Η γραμματεία θα εξετάσει το αίτημά σου. Θα λάβεις ενημέρωση εδώ. Τα μαθήματα ανοίγουν μόλις επιβεβαιωθεί η πληρωμή.</p>
      <label><input type="checkbox" disabled={busy} checked={consent===intent(selected)}
        onchange={e=>consent=e.currentTarget.checked?intent(selected):''}/>
        Ζητώ οδηγίες πληρωμής για {euro(selected.price_cents)}. Η αποστολή δεν με χρεώνει.</label>
      <button class="primary" disabled={busy||consent!==intent(selected)} onclick={submit}>Αποστολή αιτήματος</button>
    </div>
  {:else if center?.needs_review&&receipt.status==='none'}
    <p>{messages.age_review}</p>
  {/if}
</section>

<style>
  .membership,.card{display:grid;min-width:0;gap:14px;overflow-wrap:anywhere}
  .membership{margin-bottom:20px;max-width:780px}
  .card{padding:clamp(16px,3vw,26px);background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius)}
  .top,.actions,button,label{display:flex;align-items:center;gap:10px}
  .top,.actions{flex-wrap:wrap}.top{justify-content:space-between}
  h2,p,ol{margin:0}p,label{line-height:1.55}
  strong,h2{font-size:1.1rem}.offer strong{font-size:1.4rem;color:var(--lf-accent)}
  button{font:600 .94rem var(--lf-body);background:var(--lf-surface);color:var(--lf-text);border:1px solid var(--lf-line);
    border-radius:var(--lf-radius);min-height:44px;padding:10px 14px;cursor:pointer;justify-content:center;justify-self:start}
  input{width:22px;height:22px;flex-shrink:0;accent-color:var(--lf-accent)}
  label{cursor:pointer;min-height:48px}
  b,.primary{color:var(--lf-on-accent);background:var(--lf-accent)}b{border-radius:30px;padding:2px 7px}
  .plain{background:transparent;border-color:transparent;color:var(--lf-accent);padding-inline:6px}
  button:disabled{opacity:.55;cursor:default}
  ol{padding:0;list-style:none;overflow-y:auto;max-height:min(48dvh,26rem)}
  li{padding:14px;border-inline-start:3px solid transparent}li+li{border-top:1px solid var(--lf-line)}
  time,small{font-size:.875rem;color:var(--lf-muted)}.fresh{border-inline-start-color:var(--lf-accent);background:var(--lf-accent-wash)}
  .fresh time{color:var(--lf-accent)}button:focus-visible,input:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  @media(max-width:540px){.card button{width:100%}.top{gap:4px}.inbox{padding-inline:8px;gap:5px}}
</style>
