<script lang="ts">
  import MobileIcon from './MobileIcon.svelte';
  import { onMount } from 'svelte';
  import type { MobileAuthController } from '../controller.ts';
  import { parentTeamHref, type ParentTeam } from '../parent-team.ts';
  import { followChildLink } from '../parent-child-progress.ts';
  let {controller,identityId,childId,onNavigate}:{controller:MobileAuthController;identityId:string;childId:string;onNavigate?:(href:string)=>void|Promise<void>}=$props();
  let visible=$state(false), attempt=$state(0);
  let teams=$state.raw<ParentTeam[]|null>(null);
  let status=$state<'loading'|'ready'|'error'|'denied'>('loading');
  onMount(()=>{
    const update=()=>{visible=document.visibilityState==='visible';};
    update(); document.addEventListener('visibilitychange',update);
    return ()=>document.removeEventListener('visibilitychange',update);
  });
  const verifiedFamily=$derived($controller.status==='authenticated' && !$controller.busy &&
    $controller.user?.id===identityId && $controller.user.role==='parent' && $controller.user.current_role_available &&
    $controller.familyStatus==='ready' && !$controller.familyRevokingPlayerId ? $controller.family : null);
  $effect(()=>{
    const source=controller, actor=identityId, player=childId;
    void attempt;
    if (!visible || !verifiedFamily?.children.some(c=>c.id===player)) return;
    const session=source.guardianTeamSession(actor,player);
    if (!session) return;
    const operation=new AbortController();
    status='loading'; teams=null;
    void session.list(operation.signal).then(rows=>{
      if (!operation.signal.aborted && session.isCurrent()) { teams=rows; status=rows?'ready':'denied'; }
    }).catch(()=>{ if (!operation.signal.aborted && session.isCurrent()) status='error'; });
    return ()=>{operation.abort(); teams=null; status='loading';};
  });
</script>
{#if visible && status==='ready' && teams?.length}
  <nav class="team-links" aria-label="Ομάδες παίκτη">
    {#each teams as team (team.kind+':'+team.id)}
      <a href={parentTeamHref(childId,team.kind,team.id)} data-testid="parent-home-child-team"
        onclick={event=>followChildLink(event,onNavigate)}><span>{team.name}</span> <MobileIcon name="arrow" size={16}/></a>
    {/each}
  </nav>
{:else if visible && status==='denied'}
  <small>Η ομάδα δεν είναι διαθέσιμη.</small>
{:else if visible && status==='ready'}
  <small>Δεν έχει οριστεί ομάδα.</small>
{:else if visible && status==='error'}
  <button type="button" class="retry" onclick={()=>attempt++}>Επαναφόρτωση ομάδων</button>
{/if}
<style>
  .team-links { display:grid;gap:4px; min-width:0; }
  small { color:var(--lf-muted); font-size:12px; }
  .team-links a,.retry { color:var(--lf-accent); font:600 14px/1.3 var(--lf-body); text-decoration:none; text-align:start; overflow-wrap:anywhere; }
  .team-links a { display:flex; align-items:center; gap:8px;min-height:44px;border-top:1px solid var(--lf-line); }
  .team-links a:hover span{text-decoration:underline}
  .retry { min-height:44px;padding:6px 0; background:none; border:0; cursor:pointer; }
</style>
