<script lang="ts">
  import type {GroupChatRoom} from '../group-chat.ts';
  import type {components} from '../../api/schema.d.ts';
  import {managementOwner,managementReady} from '../management-scope.ts';
  import MobileIcon from './MobileIcon.svelte';

  let {context,read}:{context:components['schemas']['MobileOrganizationContextDto']|null;read:()=>Promise<GroupChatRoom[]>}=$props();
  let rooms=$state.raw<GroupChatRoom[]|null>(null);
  let failed=$state(false), attempt=$state(0);
  $effect(()=>{
    const scope=context;
    void attempt;
    rooms=null;failed=false;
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
    {#each context?.available_organizations??[] as owner (owner.id)}
      <section class="app-surface team-section">
        <h2>{owner.id==='lefteria_fc' ? 'Σύλλογος' : 'Ακαδημία'}</h2>
        {#each rooms.filter(room=>room.organization_id===owner.id) as room (room.group_id)}
          <a href={'/app?'+new URLSearchParams({tab:'chat',organization_id:owner.id,group:room.group_id})}>
            <MobileIcon name="users" size={18}/><span>{room.name}</span><MobileIcon name="arrow" size={16}/>
          </a>
        {:else}<p>Δεν υπάρχουν ενεργές ομάδες σε αυτό το πεδίο.</p>{/each}
      </section>
    {/each}
    <a class="admin-link" href="/admin/groups">Διαχείριση τμημάτων <MobileIcon name="arrow" size={15}/></a>
  {/if}
</section>
<style>
  .team-section {padding:.8rem 1rem;margin-bottom:.75rem;}
  h2 {font:700 1.05rem var(--lf-heading);margin:0 0 .4rem;}
  .team-section a,.admin-link {display:flex;align-items:center;gap:.65rem;min-height:44px;color:var(--lf-text);text-decoration:none;}
  .team-section a+a {border-top:1px solid var(--lf-line);}
  .team-section a span {flex:1;}
  .admin-link {color:var(--lf-muted);}
</style>
