<script lang="ts">
  import {onMount} from 'svelte';
  import {AccessChanged} from './assistant-knowledge.ts';
  import type {AdminAuthController} from './controller.ts';
  import type {Knowledge} from './zev-brain.ts';
  import {tasks,saveTask} from './zev-tasks.ts';

  let {auth}:{auth:AdminAuthController}=$props();
  let rows=$state.raw<Knowledge[]>([]),busy=$state(false),message=$state(''),limited=$state(false);
  let generation:number|null=null,active:AbortController|undefined;
  const open=$derived(rows.filter(r=>r.state==='draft'));
  const current=()=>auth.isSessionCurrent(generation)&&!document.hidden;
  function reset(){active?.abort();active=undefined;rows=[];busy=false;message='';}
  async function load(close?:Knowledge){
    if(!current()||busy)return;
    const c=new AbortController();active=c;busy=true;message='';
    try{
      if(close)await saveTask(close.id,close.body,c.signal,close);
      if(!current()||c.signal.aborted)return;
      const result=await tasks(c.signal);
      if(!current()||c.signal.aborted)return;
      rows=result.rows;limited=result.limited;
      if(close)message='Η ανάθεση αρχειοθετήθηκε.';
    }catch(error){
      if(c.signal.aborted)return;
      rows=[];
      if(error instanceof AccessChanged){reset();void auth.bootstrap();return;}
      message='Δεν επιβεβαιώθηκε το αποτέλεσμα. Ανανέωσε τη λίστα.';
    }finally{if(active===c){active=undefined;busy=false;}}
  }
  onMount(()=>{
    generation=auth.captureSessionGeneration();
    const unsubscribe=auth.subscribe(()=>{if(!current())reset();});
    function visibility(){if(document.hidden)reset();else void load();}
    document.addEventListener('visibilitychange',visibility);void load();
    return ()=>{unsubscribe();document.removeEventListener('visibilitychange',visibility);reset();};
  });
</script>
<section class="admin-panel" aria-labelledby="zev-tasks-title" aria-busy={busy}>
  <header><h2 id="zev-tasks-title">Αναθέσεις στον ZEV</h2>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void load()}>Ανανέωση</button></header>
  <p role="status">{busy?'Έλεγχος…':message||(!open.length?'Δεν υπάρχουν ανοιχτές αναθέσεις στη λίστα. Πες «Νέα εργασία» και μετά τι, γιατί και πότε.':'Κοινές σημειώσεις προς αξιολόγηση. Δεν εκτελούνται αυτόματα.')}</p>
  {#if limited}<small>Οι 50 πιο πρόσφατες εγγραφές</small>{/if}
  {#each open as task (task.id)}
    <article><p>{task.body}</p>
      <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void load(task)}>Αρχειοθέτηση</button></article>
  {/each}
  {#if rows.length>open.length}<details><summary>Αρχείο ({rows.length-open.length})</summary>
    {#each rows.filter(r=>r.state==='archived') as task (task.id)}<p>{task.body}</p>{/each}
  </details>{/if}
</section>
<style>
  header,article{display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap}
  article{border-top:1px solid var(--admin-line);padding:10px 0}
  h2{margin:0;font:650 1.1rem/1.35 var(--admin-type)}
  p,summary{margin:5px 0;color:var(--admin-muted);overflow-wrap:anywhere;line-height:1.55}
  summary{cursor:pointer;padding:9px 0}
</style>
