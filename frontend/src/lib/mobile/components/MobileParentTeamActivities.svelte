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
        <a class="activity" {href} onclick={e=>followChildLink(e,onNavigate)}>{@render row()}<MobileIcon name="chevron" size={16}/></a>
      {:else}
        <div class="activity">{@render row()}</div>
      {/if}</li>
    {/each}
  </ul>
{:else}<p>{empty}</p>{/if}
<style>
 ul { list-style:none; margin:0; padding:0; display:grid; }
 li {border-top:1px solid var(--lf-line);}
 .activity {display:grid; grid-template-columns:minmax(45px,auto) 1fr auto; align-items:center; gap:12px; min-height:44px; padding:7px 0; color:inherit; text-decoration:none;}
 .activity :global(svg) {transform:rotate(-90deg);color:var(--lf-accent);}
 time { color:var(--lf-accent); font:700 15px/1.2 var(--lf-heading); }
 .activity > div {display:grid; gap:3px;} p,small { margin:0; font-size:13px; color:var(--lf-muted); line-height:1.45; } .cancelled { color:#ffc29e; }
</style>
