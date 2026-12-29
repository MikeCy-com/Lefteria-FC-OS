<script lang="ts">
  import {onMount} from 'svelte';
  import {threadHref,type ShareFriend} from '../fan-stories.ts';
  import type {MobileAuthController} from '../controller.ts';
  import MobileIcon from './MobileIcon.svelte';
  let {controller}:{controller:MobileAuthController}=$props();
  let threads=$state<ShareFriend[]>([]),next=$state<number|null>(null),loading=$state(true);
  let failed=$state(false),enabled=$state(true),expanded=$state(false),broken=$state<string[]>([]);
  let request:AbortController|undefined;
  const labels={story:'Απάντηση σε ιστορία',post:'Κοινοποίηση ανάρτησης',text:'Προσωπικό μήνυμα'};
  const time=new Intl.DateTimeFormat('el-CY',{day:'numeric',month:'short',hour:'2-digit',minute:'2-digit',timeZone:'Asia/Nicosia'});
  const visible=$derived(expanded?threads:threads.slice(0,4));

  async function load(offset=0){
    request?.abort();
    const {signal}=request=new AbortController();
    loading=true;failed=false;
    try{
      const data=await controller.getShareFriends('',offset,signal);
      if(signal.aborted)return;
      const previous=data.enabled&&offset?threads:[];
      const seen=new Set(previous.map(row=>row.member_id));
      threads=[...previous,...data.items.filter(row=>row.last_message_at&&!seen.has(row.member_id))];
      enabled=data.enabled;
      next=data.items.length&&data.items.every(row=>row.last_message_at)?data.next:null;
    }catch{
      if(!signal.aborted){failed=true;threads=[];next=null;}
    }finally{if(!signal.aborted)loading=false;}
  }
  onMount(()=>{
    const refresh=()=>{
      request?.abort();threads=[];next=null;expanded=false;broken=[];
      if(!document.hidden)void load();
    };
    refresh();
    const timer=setInterval(()=>{if(!document.hidden&&!expanded&&!loading)void load();},30000);
    document.addEventListener('visibilitychange',refresh);
    return()=>{clearInterval(timer);request?.abort();document.removeEventListener('visibilitychange',refresh);};
  });
</script>

<section class="recent" aria-label="Πρόσφατες συνομιλίες" aria-busy={loading}>
  <header>
    <h3>Μηνύματα</h3>
    <button class="refresh" type="button" disabled={loading} aria-label="Ανανέωση συνομιλιών"
      onclick={()=>{expanded=false;void load();}}><MobileIcon name="refresh" size={18}/></button>
  </header>
  {#if failed}<p role="alert">Δεν φορτώθηκαν οι συνομιλίες. Πάτησε ανανέωση.</p>
  {:else if loading&&!threads.length}<p role="status">Φόρτωση συνομιλιών…</p>
  {:else if !enabled}
    <p>Τα μηνύματα δεν είναι διαθέσιμα. <a href="/app?tab=home&channel=members&view=settings">Ρυθμίσεις επικοινωνίας</a></p>
  {:else if !threads.length}<p>Οι προσωπικές σου συνομιλίες θα εμφανίζονται εδώ.</p>
  {:else}
    {#each visible as friend (friend.member_id)}
      <a class="chat" href={threadHref(friend.member_id)}>
        <span class="portrait">
          {#if friend.avatar_url&&!broken.includes(friend.member_id)}
            <img src={friend.avatar_url} alt="" width="44" height="44" loading="lazy"
              onerror={()=>broken=[...broken,friend.member_id]}/>
          {:else}{friend.name.trim().charAt(0)}{/if}
        </span>
        <span class="who"><strong>{friend.name}</strong>
          <small>{friend.outgoing?'Εσύ · ':''}{labels[friend.last_kind??'text']}</small>
        </span>
        {#if friend.last_message_at}
          <time datetime={friend.last_message_at}>{time.format(new Date(friend.last_message_at))}</time>
        {/if}
        <MobileIcon name="chevron" size={16}/>
      </a>
    {/each}
    {#if !expanded&&threads.length>4}
      <button class="more" type="button" onclick={()=>expanded=true}>Όλες οι συνομιλίες</button>
    {:else if next!==null}
      <button class="more" type="button" disabled={loading} onclick={()=>void load(next??0)}>Παλαιότερες συνομιλίες</button>
    {/if}
    {#if expanded}<button class="more" type="button" onclick={()=>{expanded=false;void load();}}>Λιγότερα</button>{/if}
  {/if}
</section>

<style>
  .recent{background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius);margin:14px 0 20px;overflow:hidden}
  header,.chat{display:flex;align-items:center;gap:12px;padding:4px 14px}
  header{justify-content:space-between}
  h3{margin:0;font-size:17px}
  p{margin:0;padding:4px 14px 18px;font-size:14px}
  button,p a{color:var(--lf-accent);font:inherit;font-weight:700}
  button{border:0;background:transparent;min-height:44px;min-width:44px;cursor:pointer}
  .refresh{display:grid;place-items:center}
  .more{width:100%;border-top:1px solid var(--lf-line);font-size:14px}
  .chat{padding-block:12px;border-top:1px solid var(--lf-line);color:var(--lf-text);text-decoration:none}
  .portrait{display:grid;place-items:center;flex:0 0 44px;height:44px;border-radius:50%;overflow:hidden;background:var(--lf-accent);color:var(--lf-on-accent);font-weight:800}
  img{width:100%;height:100%;object-fit:cover}
  .who{min-width:0;flex:1}
  .who>*{display:block;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
  small,time{font-size:12px}
  time{max-width:78px;text-align:right;font-variant-numeric:tabular-nums}
  :is(a,button):focus-visible{outline:2px solid var(--lf-accent);outline-offset:-3px}
  @media(max-width:420px){.chat{gap:8px;padding-inline:10px}time{max-width:54px}}
</style>
