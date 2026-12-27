<script lang="ts">
  import MobileFanConversations from './MobileFanConversations.svelte';
  import MobileFanTopics from './MobileFanTopics.svelte';
  import {topicHref,topicKey} from '../fan-social-text.ts';
  import {goto} from '$app/navigation';
  import {publishedPlayerHref} from '../published-player.ts';
  import MobileFanPlayerLinks from './MobileFanPlayerLinks.svelte';
  import IconAction from '../../public/IconAction.svelte';
  import RecordActions from '../../public/RecordActions.svelte';
  import {onMount,untrack} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {FanTarget,FanTargetKind} from '../fan-social.ts';
  import {confirmFollowChange} from '../fan-action-guards.ts';
  import type {NetworkMember} from '../fan-community-network.ts';
  import {fanCreatorHref} from '../fan-social.ts';
  import MobileIcon from './MobileIcon.svelte';
  let {controller,mode='discover',initialQuery=''}:{controller:MobileAuthController;mode?:'discover'|'friends'|'following';initialQuery?:string}=$props();
  let rows=$state<FanTarget[]>([]),friends=$state<NetworkMember[]>([]),kind=$state<FanTargetKind|'all'>('all'),query=$state(untrack(()=>initialQuery)),next=$state<number|null>(null),loading=$state(true),busy=$state(''),error=$state('');
  let alive=false,revision=0;
  let topics=$state<string[]>([]),topicsFailed=$state(false),topicsLoading=$state(false);
  let topicsRequest:AbortController|undefined;
  async function loadTopics(){
    topicsRequest?.abort();
    const {signal}=topicsRequest=new AbortController();
    topicsLoading=true;topicsFailed=false;
    try{
      const data=await controller.getFanTopics(signal);
      if(alive&&!signal.aborted)topics=data;
    }catch{if(alive&&!signal.aborted){topics=[];topicsFailed=true;}}
    finally{if(alive&&!signal.aborted)topicsLoading=false;}
  }
  const labels={all:'Όλοι',fan:'Φίλαθλοι',official:'Επίσημες σελίδες',player:'Παίκτες'} as const;
  async function load(offset=0){
    const tag=topicKey(query);
    if(mode==='discover'&&offset===0&&query.trim().startsWith('#')&&tag){
      await goto(topicHref(query.trim().slice(1)));return;
    }
    const request=++revision;loading=true;error='';
    if(offset===0){rows=[];friends=[];next=null;}
    try{
      if(mode==='friends'){
        const page=await controller.findFanMembers('following','',null,offset);
        if(alive&&request===revision){const mutual=page.items.filter(row=>row.relationship==='active'&&row.inbound==='active');friends=offset?[...friends,...mutual]:mutual;next=page.next_offset;}
      }else{
        const page=await controller.getFanSocialTargets(kind,mode==='following'?'following':'discover',query.trim().replace(/^@/,''),offset);
        if(alive&&request===revision){rows=offset?[...rows,...page.items.filter(row=>!rows.some(old=>old.kind===row.kind&&old.id===row.id))]:page.items;next=page.next_offset;}
      }
    }catch(cause){if(alive&&request===revision){rows=[];friends=[];error=cause&&typeof cause==='object'&&'status'in cause&&(cause.status===403||cause.status===404)?'Για να συνδεθείς με άλλα μέλη, ολοκλήρωσε τον έλεγχο του προφίλ σου.':'Η λίστα δεν φορτώθηκε. Δοκίμασε ξανά.';}}
    finally{if(alive&&request===revision)loading=false;}}
  async function openPlayer(row:FanTarget){
    if(busy||row.kind!=='player'||row.organization_id!=='lefteria_fc')return;
    busy=row.id;error='';
    const version=revision;
    try{
      const destination=await publishedPlayerHref(row.id);
      if(alive&&version===revision)await goto(destination);
    }catch{if(alive&&version===revision)error='Το δημόσιο προφίλ δεν είναι διαθέσιμο αυτή τη στιγμή.';}
    finally{if(alive)busy='';}
  }
  async function follow(row:FanTarget){
    if(busy)return;
    if(!confirmFollowChange(row.relationship))return;
    busy=row.kind+':'+row.id;error='';
    try{await controller.changeFanSocialFollow(row.kind,row.id,row.relationship==='none'?'follow':'unfollow');if(alive)await load();}
    catch(cause){if(alive)error=cause instanceof Error?cause.message:'Η ακολούθηση δεν επιβεβαιώθηκε.';}finally{if(alive)busy='';}}
  onMount(()=>{
    function refresh(){
      if(mode!=='discover')return;
      topicsRequest?.abort();topics=[];
      if(!document.hidden)void loadTopics();
    }
    alive=true;void load();refresh();
    document.addEventListener('visibilitychange',refresh);
    return()=>{alive=false;revision++;topicsRequest?.abort();document.removeEventListener('visibilitychange',refresh);};
  });
</script>
<section class="connections" data-testid="fan-social-connections">
  <header><span>Η ΚΟΙΝΟΤΗΤΑ ΜΑΣ</span><h2>{mode==='friends'?'Οι φίλοι σου':mode==='following'?'Ακολουθείς':'Βρες την κερκίδα σου'}</h2><p>{mode==='friends'?'Φίλοι είναι τα μέλη με τα οποία ακολουθείτε ο ένας τον άλλο.':'Επίσημες σελίδες, φίλαθλοι και δημόσια προφίλ παικτών.'}</p></header>
  {#if mode!=='friends'}<form onsubmit={event=>{event.preventDefault();void load();}}><label><MobileIcon name="search" size={18}/><input bind:value={query} maxlength="64" placeholder={mode==='discover'?'Όνομα, @μέλος ή #θέμα':'Όνομα ή όνομα χρήστη'} aria-label="Αναζήτηση κοινότητας"/></label><button disabled={loading}>Αναζήτηση</button></form>
    {#if mode==='discover'}
      {#if !query.trim()}<MobileFanTopics {controller} discover onChange={()=>void loadTopics()}/>{/if}
      {#if !query.trim()&&topics.length}
        <section class="topics" aria-label="Δημοφιλή θέματα">
          <h3>Στην κερκίδα αυτή την εβδομάδα</h3>
          <div>{#each topics as tag,index (tag)}
            <a href={topicHref(tag)}><span>{String(index+1).padStart(2,'0')}</span>#{tag}</a>
          {/each}</div>
        </section>
      {:else if !query.trim()&&topicsFailed}
        <button type="button" class="topic-search" onclick={()=>void loadTopics()}>Επαναφόρτωση θεμάτων</button>
      {:else if topicsLoading&&!query.trim()}<p class="hint" role="status">Φόρτωση θεμάτων…</p>
      {/if}
      {#if topicKey(query)&&!query.trim().startsWith('@')}
        <a class="topic-search" href={topicHref(query.trim().replace(/^#/,''))}>Αναζήτηση αναρτήσεων με #{query.trim().replace(/^#/,'')} →</a>
      {:else if !query}<p class="hint">Γράψε # και μια λέξη για να βρεις αναρτήσεις.</p>{/if}
    {/if}
    <nav aria-label="Τύπος προφίλ">{#each Object.entries(labels) as [key,label]}<button type="button" aria-pressed={kind===key} disabled={loading} onclick={()=>{kind=key as FanTargetKind|'all';void load();}}>{label}</button>{/each}</nav>{/if}
  {#if mode==='friends'}<MobileFanConversations {controller}/>{/if}
  <div class="connection-grid">
    {#each rows as row(row.kind+':'+row.id)}<article><div class="avatar">{#if row.avatar_url}<img src={row.avatar_url} alt=""/>{:else}<MobileIcon name={row.kind==='official'?'crest':'user'} size={26}/>{/if}</div>
      <div class="identity"><small>{row.kind==='official'?'Επίσημη σελίδα':row.kind==='player'?'Παίκτης πρώτης ομάδας':'Φίλαθλος'}</small><h3>{row.display_name}</h3>{#if row.handle}<span>@{row.handle}</span>{/if}{#if row.bio}<p>{row.bio}</p>{/if}</div>
      <div class="connection-actions"><RecordActions label={'Σύνδεση: '+row.display_name} context={`${$controller.user?.id}:${$controller.user?.role}:${row.kind}:${row.id}:${row.relationship}:${row.can_follow}:${row.can_message}`}>
        {#snippet primary()}{#if row.kind==='player'}
          <IconAction action="view" label="Προφίλ παίκτη" aria-label={'Προφίλ παίκτη '+row.display_name} disabled={!!busy} onclick={()=>void openPlayer(row)}/>
        {:else if row.member_id}<IconAction action="view" label="Δημοσιεύσεις" aria-label={'Δημοσιεύσεις: '+row.display_name} href={fanCreatorHref(row.member_id)}/>{:else if row.kind==='official'}<IconAction action="view" label="Δημοσιεύσεις σελίδας" href={'/app?tab=home&channel=community&official='+row.id}/>{/if}{/snippet}
        {#snippet more()}{#if row.can_follow||row.relationship!=='none'}<button type="button" disabled={!!busy} data-danger={row.relationship!=='none'||undefined} class:active={row.relationship==='active'} onclick={()=>void follow(row)}>{row.relationship==='active'?'Ακολουθείς ✓':row.relationship==='pending'?'Ακύρωση αιτήματος':row.kind==='fan'?'Αίτημα ακολούθησης':'Ακολούθησε'}</button>{/if}
        {#if row.kind==='player'&&row.member_id}<a class="message" href={fanCreatorHref(row.member_id)}>Δημοσιεύσεις παίκτη</a>{/if}
        {#if row.can_message&&row.member_id}<a class="message" href={'/app?tab=home&channel=members&view=thread&member='+row.member_id}><MobileIcon name="messages" size={17}/>Μήνυμα</a>{/if}
        {#if row.kind==='fan'&&row.member_id}<a class="manage" href={'/app?tab=home&channel=members&view=member&member='+row.member_id}>Διαχείριση σύνδεσης</a>{/if}
        {/snippet}</RecordActions></div></article>{/each}
    {#each friends as friend(friend.member_id)}<article><div class="avatar"><MobileIcon name="users" size={26}/></div><div class="identity"><small>Αμοιβαία ακολούθηση</small><h3>{friend.display_name}</h3><span>@{friend.handle}</span>{#if friend.bio}<p>{friend.bio}</p>{/if}</div>
      <div class="connection-actions"><RecordActions label={'Σύνδεση: '+friend.display_name} context={`${$controller.user?.id}:${$controller.user?.role}:${friend.member_id}:${friend.can_message}`}>{#snippet primary()}<IconAction action="view" label="Δημοσιεύσεις" aria-label={'Δημοσιεύσεις: '+friend.display_name} href={fanCreatorHref(friend.member_id)}/>{/snippet}{#snippet more()}{#if friend.can_message}<a class="message" href={'/app?tab=home&channel=members&view=thread&member='+friend.member_id}><MobileIcon name="messages" size={17}/>Στείλε μήνυμα</a>{/if}{/snippet}</RecordActions>{#if !friend.can_message}<p>Τα μηνύματα δεν είναι ενεργά για αυτή τη σύνδεση.</p>{/if}</div></article>{/each}
  </div>
  {#if loading}<p role="status">Φόρτωση προφίλ…</p>{:else if !rows.length&&!friends.length&&!error}<div class="empty"><MobileIcon name="users" size={32}/><h3>{mode==='friends'?'Οι νέες φιλίες ξεκινούν με μια σύνδεση':'Δεν βρέθηκαν προφίλ'}</h3><p>{mode==='friends'?'Ακολούθησε ένα μέλος και αποδέξου το δικό του αίτημα για να γίνετε φίλοι.':'Δοκίμασε άλλο όνομα ή ενότητα.'}</p></div>{/if}
  {#if error}<p role="alert">{error}</p><button disabled={loading} onclick={()=>void load()}>Δοκίμασε ξανά</button>{/if}
  {#if next!==null}<button disabled={loading} onclick={()=>next!==null&&void load(next)}>Περισσότερα προφίλ</button>{/if}
  <div class="settings-links"><a href="/app?tab=home&channel=members&view=requests">Αιτήματα ακολούθησης</a><a href="/app?tab=home&channel=members&view=settings">Ορατότητα & επικοινωνία</a><a href="/app?tab=home&channel=members&view=blocked">Αποκλεισμοί</a></div>
  <MobileFanPlayerLinks {controller}/>
</section>
<style>
  .connections{width:min(100%,64rem);margin:auto}header{margin-bottom:20px}header>span,.identity small{font-size:11px;letter-spacing:.05em;color:var(--lf-accent)}h2{font:800 clamp(28px,4vw,42px)/1 var(--lf-heading);margin:8px 0}header p,.empty p{color:var(--lf-muted);font-size:13px;line-height:1.5}form{display:flex;gap:8px}form label{display:flex;align-items:center;gap:8px;flex:1;background:var(--lf-surface);border:1px solid var(--lf-line);padding:0 12px;border-radius:var(--lf-radius)}input{width:100%;min-width:0;background:transparent;color:var(--lf-text);border:0;min-height:44px;font:inherit}nav{display:flex;gap:8px;overflow:auto;margin:12px 0 20px}button,a{min-height:44px;box-sizing:border-box;font:600 13px var(--lf-body)}button{padding:8px 12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface);color:var(--lf-text);cursor:pointer}nav button{white-space:nowrap}button.active,button[aria-pressed=true]{border-color:var(--lf-accent);color:var(--lf-accent)}
  .connection-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,280px),1fr));gap:16px}article{display:grid;grid-template-columns:52px 1fr;gap:12px;padding:20px;border:1px solid var(--lf-line);border-radius:12px;background:var(--lf-surface)}.avatar{display:grid;place-items:center;align-self:start;width:52px;height:52px;border-radius:50%;overflow:hidden;background:var(--lf-elevated);color:var(--lf-accent)}.avatar img{width:100%;height:100%;object-fit:cover}.identity{min-width:0}.identity h3{margin:4px 0;font:700 24px/1.1 var(--lf-heading);overflow-wrap:anywhere}.identity>span{font-size:12px;color:var(--lf-muted)}.identity p{font-size:12px;color:var(--lf-muted);line-height:1.5;overflow-wrap:anywhere}.connection-actions{grid-column:1/-1;display:flex;gap:8px;flex-wrap:wrap;align-items:center}.connection-actions a,.settings-links a{display:inline-flex;align-items:center;gap:6px;color:var(--lf-accent);text-decoration:none;padding:8px}.connection-actions .message{background:var(--lf-accent);color:var(--lf-on-accent);padding:10px 12px;border-radius:var(--lf-radius)}.connection-actions .manage{color:var(--lf-muted);font-size:11px}.connection-actions p{font-size:12px;color:var(--lf-muted)}.empty{text-align:center;padding:40px 20px;background:var(--lf-surface);border:1px dashed var(--lf-line);border-radius:12px}.empty :global(svg){color:var(--lf-accent)}.settings-links{display:flex;gap:16px;flex-wrap:wrap;margin-top:24px;border-top:1px solid var(--lf-line)}
  .topics{min-width:0;margin-block:16px}
  .topics h3{margin:0 0 8px;font:800 21px/1.1 var(--lf-heading)}
  .topics>div{display:flex;gap:8px;overflow-x:auto;scroll-snap-type:x proximity;padding:4px 0 10px}
  .topics a{display:flex;align-items:center;gap:10px;font-weight:700;color:var(--lf-text);background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius);scroll-snap-align:start;min-height:48px;flex:none;padding:0 14px;max-width:80%;overflow-wrap:anywhere;text-decoration:none}
  .topics span{color:var(--lf-accent);font:800 22px/1 var(--lf-heading)}
  .topics a:first-child{background:var(--lf-accent-wash);border-color:var(--lf-brand-edge)}
  .topic-search{display:flex;align-items:center;min-height:44px;background:var(--lf-accent-wash);color:var(--lf-accent);padding:4px 12px;overflow-wrap:anywhere;font-weight:700}
  .hint{color:var(--lf-muted);font-size:13px}
</style>
