<script lang="ts">
  import type {GroupChatRoom} from '../group-chat.ts';
  import type {components} from '../../api/schema.d.ts';
  import {managementOwner,managementReady} from '../management-scope.ts';
  import MobileIcon from './MobileIcon.svelte';

  let {context,read}:{context:components['schemas']['MobileOrganizationContextDto']|null;read:()=>Promise<GroupChatRoom[]>}=$props();
  let rooms=$state.raw<GroupChatRoom[]|null>(null);
  let query=$state('');
  const normalize=(text:string)=>text.trim().normalize('NFD').replace(/\p{M}/gu,'').toLocaleLowerCase('el-GR').replace(/ς/g,'σ');
  const term=$derived(normalize(query));
  const sections=$derived((context?.available_organizations??[]).map(owner=>{
    const name=owner.id==='lefteria_fc'?'Σύλλογος':'Ακαδημία';
    const assigned=rooms?.filter(room=>room.organization_id===owner.id)??[];
    return {owner,name,assigned,matches:term ? assigned.filter(room=>normalize(name+' '+room.name).includes(term)) : assigned};
  }));
  const found=$derived(sections.reduce((sum,item)=>sum+item.matches.length,0));
  let failed=$state(false), attempt=$state(0);
  $effect(()=>{
    const scope=context;
    void attempt;
    rooms=null;failed=false;query='';
    if(!managementReady(scope))return;
    let current=true;
    read().then(items=>{
      if(!current)return;
      if(items.some(item=>!managementOwner(scope,item.organization_id)))failed=true;
      else rooms=items;
    }).catch(()=>{if(current)failed=true;});
    return ()=>{current=false;};
  });
</script>
<section class="app-destination" aria-labelledby="management-teams-title">
  <header class="app-workspace-heading"><h1 id="management-teams-title">Ομάδες &amp; Τμήματα</h1></header>
  {#if !managementReady(context) || failed}
    <p role="status">Δεν ήταν δυνατή η επιβεβαίωση των ομάδων.</p>
    {#if failed}<button type="button" onclick={()=>attempt++}>Επανάληψη</button>{/if}
  {:else if !rooms}<p role="status">Φόρτωση ομάδων…</p>
  {:else}
    {#if rooms.length>1}
      <label class="team-search"><MobileIcon name="search" size={18}/>
        <input type="search" aria-label="Αναζήτηση ομάδας ή τμήματος" placeholder="Ομάδα ή τμήμα" bind:value={query}
          data-testid="management-room-search" autocomplete="off" maxlength="100"/>
      </label>
      {#if term}
        <p class="results" role="status">{found ? 'Αποτελέσματα · '+found+' / '+rooms.length : 'Δεν βρέθηκε ομάδα με αυτό το όνομα.'}</p>
      {/if}
    {/if}
    <div class="team-grid">
    {#each sections as {owner,name,assigned,matches} (owner.id)}
      {#if !term||matches.length}
      <section class="app-surface team-section">
        <h2>{name} <small>{matches.length}{term?' / '+assigned.length:''}</small></h2>
        {#each matches as room (room.group_id)}
          <a href={'/app?'+new URLSearchParams({tab:'chat',organization_id:owner.id,group:room.group_id})}>
            <MobileIcon name="messages" size={18}/><span>{room.name}<small>Άνοιγμα συζήτησης</small></span><MobileIcon name="arrow" size={16}/>
          </a>
        {:else}<p>Δεν υπάρχουν ενεργές ομάδες σε αυτό το πεδίο.</p>{/each}
      </section>
      {/if}
    {/each}
    </div>
    <a class="admin-link" href="/admin/groups">Διαχείριση τμημάτων <MobileIcon name="arrow" size={15}/></a>
  {/if}
</section>
<style>
  .team-search {display:flex;align-items:center;gap:12px;padding:0 14px;min-height:48px;color:var(--lf-accent);background:var(--lf-surface);border:1px solid var(--lf-line)}
  .team-search:focus-within {outline:2px solid var(--lf-accent)}
  .team-search input {width:100%;min-width:0;background:transparent;color:var(--lf-text);font-size:16px;border:0;outline:none;min-height:44px}
  .results {margin:0;color:var(--lf-muted)}
  .team-grid {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,320px),1fr));gap:16px;align-items:start}
  .team-grid:empty {display:none}
  .team-grid .team-section {padding:16px;border-top:3px solid var(--lf-accent)}
  .team-section h2 {font:700 var(--lf-workspace-section)/1.2 var(--lf-heading);margin:0;display:flex;justify-content:space-between}
  h2 small {color:var(--lf-accent);font-variant-numeric:tabular-nums}
  .team-section a,.admin-link {display:flex;align-items:center;gap:.65rem;min-height:44px;color:var(--lf-text);text-decoration:none;}
  .team-section a+a {border-top:1px solid var(--lf-line);}
  .team-section a {padding-block:14px;color:var(--lf-accent)}
  .team-section a span {flex:1;color:var(--lf-text);font-size:17px;font-weight:600;overflow-wrap:anywhere}
  .team-section a:hover span {color:var(--lf-accent)}
  .team-section a small {display:block;font-size:14px;margin-top:3px;font-weight:400;color:var(--lf-muted)}
  .admin-link {color:var(--lf-accent);width:fit-content}
  button {min-height:44px;color:var(--lf-accent);background:var(--lf-surface);border:1px solid var(--lf-line)}
</style>
