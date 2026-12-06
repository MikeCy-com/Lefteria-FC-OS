<script lang="ts">
  import {browser} from '$app/env';
  import {untrack} from 'svelte';
  import PublicImage from '../public/PublicImage.svelte';
  import {scopedGroupInsights,publishedStat} from './group-published-insights.ts';
  type Owner='lefteria_fc'|'lefteria_fc_academy';
  let {organization,groupId,actorId}:{organization:Owner;groupId:string;actorId:string}=$props();
  let data=$state<ReturnType<typeof scopedGroupInsights>>(null);
  let loading=$state(false),failed=$state(false),refresh=$state(0);
  let tab=$state<'statistics'|'gallery'>('statistics');
  const stats=[['appearances','Συμμετοχές'],['goals','Γκολ'],['assists','Ασίστ'],['minutes_played','Λεπτά'],['yellow_cards','Κίτρινες'],['red_cards','Κόκκινες']] as const;
  $effect(()=>{
    const owner=organization,id=groupId,actor=actorId;
    void refresh;
    data=null;failed=false;loading=false;
    if(!browser||!actor||!id)return;
    const controller=new AbortController();loading=true;
    untrack(()=>void(async()=>{
      try{
        const res=await fetch('/api/public/sections?organization_id='+encodeURIComponent(owner),{credentials:'same-origin',cache:'no-store',signal:controller.signal});
        if(!res.ok)throw Error('Unavailable');
        const result=scopedGroupInsights(await res.json(),owner,id);
        if(!result)throw Error('Invalid projection');
        if(!controller.signal.aborted)data=result;
      }catch{if(!controller.signal.aborted)failed=true;}
      finally{if(!controller.signal.aborted)loading=false;}
    })());
    return()=>controller.abort();
  });
</script>
<section class="insights" data-testid="admin-group-published-insights">
  <header><h4>Στατιστικά & φωτογραφίες</h4><button type="button" disabled={loading} onclick={()=>refresh++}>Ανανέωση</button></header>
  <div class="tabs" role="group" aria-label="Δημοσιευμένα στοιχεία">
    <button type="button" aria-pressed={tab==='statistics'} onclick={()=>tab='statistics'}>Στατιστικά</button>
    <button type="button" aria-pressed={tab==='gallery'} onclick={()=>tab='gallery'}>Γκαλερί</button>
  </div>
  {#if loading}<p role="status">Φόρτωση…</p>
  {:else if failed}<p role="alert">Τα δημοσιευμένα στοιχεία δεν είναι διαθέσιμα.</p>
  {:else if data}
    {#if tab==='statistics'}
      <section class="match-record" aria-label="Αποτελέσματα ομάδας">
        <h5>Απολογισμός δημοσιευμένων αγώνων</h5>
        {#if data.matchRecord}
          <div class="record-grid">
            {#each [['Αγώνες',data.matchRecord.played],['Νίκες',data.matchRecord.wins],['Ισοπαλίες',data.matchRecord.draws],['Ήττες',data.matchRecord.losses],['Γκολ υπέρ',data.matchRecord.goalsFor],['Γκολ κατά',data.matchRecord.goalsAgainst]] as item}
              <div><span>{item[0]}</span><strong>{item[1]}</strong></div>
            {/each}
          </div>
          {#if data.matchRecord.unrecorded}<p class="hint">{data.matchRecord.unrecorded} ολοκληρωμένοι αγώνες χωρίς επαληθεύσιμο αποτέλεσμα ή πλευρά ομάδας.</p>{/if}
          <p class="hint">Σύνολα από τους διαθέσιμους δημοσιευμένους αγώνες, όχι πλήρης εποχιακή κατάταξη.</p>
        {:else}<p class="hint">Δεν υπάρχουν διαθέσιμα επαληθευμένα δεδομένα αγώνων.</p>{/if}
      </section>
      <p class="hint">Δημοσιευμένα ατομικά στατιστικά των παικτών του τμήματος, όχι καταγραφή ανά αγώνα ή τμήμα.</p>
      {#if data.players.length}
        <div class="scroll"><table><caption class="sr-only">Δημοσιευμένα στατιστικά παικτών</caption>
          <thead><tr><th scope="col">Παίκτης</th>{#each stats as stat}<th scope="col">{stat[1]}</th>{/each}</tr></thead>
          <tbody>{#each data.players as player (player.id)}
            <tr><th scope="row">{player.name}</th>{#each stats as stat}<td>{publishedStat(player.statistics?.[stat[0]])??'—'}</td>{/each}</tr>
          {/each}</tbody></table></div>
      {:else}<p>Δεν υπάρχουν δημοσιευμένα στοιχεία παικτών για το τμήμα.</p>{/if}
    {:else}
      <p class="hint">Μόνο δημοσιευμένες φωτογραφίες που έχουν αντιστοιχιστεί στο συγκεκριμένο τμήμα.</p>
      <div class="gallery">{#each data.gallery as photo (photo.id)}
        <figure><PublicImage src={photo.image_url} alt={photo.title}/><figcaption>{photo.title}{#if photo.description}<small>{photo.description}</small>{/if}</figcaption></figure>
      {:else}<p>Δεν υπάρχουν δημοσιευμένες φωτογραφίες για το τμήμα.</p>{/each}</div>
    {/if}
  {/if}
</section>
<style>
  .insights{display:grid;gap:14px;min-width:0}
  header,.tabs{display:flex;align-items:center;gap:10px;flex-wrap:wrap}
  header{justify-content:space-between}h4,p{margin:0}
  button{min-height:40px;padding:8px 14px;border:1px solid var(--admin-line);border-radius:6px;color:inherit;background:var(--admin-surface);cursor:pointer}
  button[aria-pressed=true]{border-color:var(--admin-accent-border);color:var(--admin-accent)}
  .hint{font-size:13px;color:var(--admin-muted,var(--admin-muted))}
  .match-record{display:grid;gap:8px}.match-record h5{margin:0;font-size:15px}
  .record-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,100px),1fr));gap:8px}
  .record-grid>div{display:grid;gap:5px;padding:10px;border:1px solid var(--admin-line);border-radius:6px;background:var(--admin-surface)}
  .record-grid span{font-size:12px;color:var(--admin-muted,var(--admin-muted))}.record-grid strong{font-size:21px;color:var(--admin-accent);font-variant-numeric:tabular-nums}
  .scroll{overflow-x:auto}table{width:100%;min-width:650px;border-collapse:collapse;text-align:left}
  th,td{padding:10px;border-bottom:1px solid var(--admin-line)}
  .gallery{display:grid;grid-template-columns:repeat(auto-fill,minmax(min(100%,180px),1fr));gap:12px}
  figure{margin:0;border:1px solid var(--admin-line);border-radius:8px;overflow:hidden}
  figure :global(img){width:100%;aspect-ratio:4/3;object-fit:cover}
  figcaption{padding:10px}small{display:block}
</style>
