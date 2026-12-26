<script lang="ts">
  import { formatCalendarDate } from '../calendar.ts';
  import { followChildLink } from '../parent-child-progress.ts';
  import { parentTeamActivityHref, type ParentTeam, type TeamActivity } from '../parent-team.ts';
  import MobileIcon from './MobileIcon.svelte';
  let {activities,empty,childId,team,onNavigate}:{
    activities:TeamActivity[];empty:string;childId:string;team:ParentTeam;onNavigate:(href:string)=>void|Promise<void>;
  }=$props();
</script>
{#if activities.length}
  <ul>
    {#each activities as item (item.kind+':'+item.id)}
      {@const href=parentTeamActivityHref(childId, team, item)}
      {#snippet row()}<time datetime={item.date}>{formatCalendarDate(item.date,{day:'numeric',month:'short'})}{item.end_date!==item.date?' – '+formatCalendarDate(item.end_date,{day:'numeric',month:'short'}):''}</time>
        <div><strong>{item.title}</strong>
          {#if item.start_time || item.location}<small>{[item.start_time?.slice(0,5),item.location].filter(Boolean).join(' · ')}</small>{/if}
          {#if item.is_cancelled}<small class="cancelled">Ακυρώθηκε</small>{/if}
        </div>{/snippet}
      <li>{#if href}
        <a class="activity" class:cancelled-event={item.is_cancelled} {href} onclick={e=>followChildLink(e,onNavigate)}>{@render row()}<MobileIcon name="chevron" size={16}/></a>
      {:else}
        <div class="activity">{@render row()}</div>
      {/if}</li>
    {/each}
  </ul>
{:else}<p>{empty}</p>{/if}
<style>
 ul { list-style:none; margin:0; padding:0; display:grid; }
 li {border-top:1px solid var(--lf-line);}
 .activity {display:grid; grid-template-columns:minmax(54px,auto) minmax(0,1fr) auto; align-items:center; gap:12px; min-height:60px; padding:10px 0; color:inherit; text-decoration:none;}
 .activity :global(svg) {transform:rotate(-90deg);color:var(--lf-accent);}
 time{color:var(--lf-accent);font:700 16px/1.3 var(--lf-heading);background:var(--lf-elevated);padding:9px 5px;text-align:center;max-width:5rem}
 .activity strong{font-size:16px}
 .activity{overflow-wrap:anywhere}
 a.activity:hover strong{color:var(--lf-accent)}
 .cancelled-event time{color:var(--lf-muted)}
 .cancelled{font-weight:700}
 .activity > div {display:grid; gap:3px;} p,small { margin:0; font-size:14px; color:var(--lf-muted); line-height:1.45; } .cancelled { color:#ffc29e; }
</style>
