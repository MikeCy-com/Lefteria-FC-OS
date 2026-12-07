<script lang="ts">
  import { formatCalendarDate } from '../calendar.ts';
  import type { TeamActivity } from '../parent-team.ts';
  let {activities,empty}:{activities:TeamActivity[];empty:string}=$props();
</script>
{#if activities.length}
  <ul>
    {#each activities as item (item.kind+':'+item.id)}
      <li><time datetime={item.date}>{formatCalendarDate(item.date,{day:'numeric',month:'short'})}{item.end_date!==item.date?' – '+formatCalendarDate(item.end_date,{day:'numeric',month:'short'}):''}</time>
        <div><strong>{item.title}</strong>
          {#if item.start_time || item.location}<small>{[item.start_time?.slice(0,5),item.location].filter(Boolean).join(' · ')}</small>{/if}
          {#if item.is_cancelled}<small class="cancelled">Ακυρώθηκε</small>{/if}
        </div>
      </li>
    {/each}
  </ul>
{:else}<p>{empty}</p>{/if}
<style>
 ul { list-style:none; margin:0; padding:0; display:grid; }
 li { display:grid; grid-template-columns:minmax(45px,auto) 1fr; align-items:center; gap:12px; padding:10px 0; border-top:1px solid var(--lf-line); }
 time { color:var(--lf-accent); font:700 15px/1.2 var(--lf-heading); }
 li div { display:grid; gap:3px; } p,small { margin:0; font-size:13px; color:var(--lf-muted); line-height:1.45; } .cancelled { color:#ffc29e; }
</style>
