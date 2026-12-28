<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import {validFanHubLesson,type FanHubLessonPage} from '../mobile/fan-payabl.ts';
  let {session,onExpired}:{session:string;onExpired:()=>void}=$props();
  let lesson=$state<FanHubLessonPage|null>(null);
  let busy=$state(true),error=$state('');
  const pending=new AbortController();
  async function load(complete=false){
    const previous=lesson?.next;
    if(complete&&(!previous||busy))return;
    busy=true;lesson=null;error='';
    const api=createApiClient({baseUrl:location.origin});
    const options={credentials:'omit' as const,redirect:'error' as const,headers:{Authorization:'Bearer '+session},
      signal:AbortSignal.any([pending.signal,AbortSignal.timeout(15000)])};
    try{
      if(complete&&previous){
        const result=await api.POST('/api/playerx/lessons/complete',{...options,body:{
          content_id:previous.id,revision_id:previous.revision_id
        }});
        if(pending.signal.aborted)return;
        if([401,403].includes(result.response.status)){onExpired();return;}
        if(!result.response.ok||result.data?.completed_id!==previous.id||
          result.data.completed_revision_id!==previous.revision_id)throw Error();
      }
      const result=await api.GET('/api/playerx/lessons/next',options);
      if(pending.signal.aborted)return;
      if([401,403].includes(result.response.status)){onExpired();return;}
      if(!result.response.ok||!validFanHubLesson(result.data,'lefteria_fc_academy','player'))throw Error();
      lesson=result.data;
    }catch{if(!pending.signal.aborted)error='Δεν επιβεβαιώθηκε το τρέχον μάθημα. Ανανέωσε για να δεις την πρόοδό σου.';}
    finally{if(!pending.signal.aborted)busy=false;}
  }
  onMount(()=>{void load();return()=>pending.abort();});
</script>

<section class="app-surface">
  {#if busy}<p role="status">Έλεγχος μαθήματος…</p>
  {:else if error}<p role="alert">{error}</p><button onclick={()=>void load()}>Ανανέωση</button>
  {:else if lesson?.next}
    <h2>{lesson.next.title}</h2><p>{lesson.next.body}</p>
    <button class="primary" onclick={()=>void load(true)}>Ολοκλήρωση μαθήματος</button>
  {:else}<p>Έχεις ολοκληρώσει όλα τα διαθέσιμα μαθήματα.</p>{/if}
</section>
<style>
  p{white-space:pre-wrap;overflow-wrap:anywhere;line-height:1.7;max-width:70ch}
  button{font:700 1rem var(--lf-body);background:var(--lf-accent);color:var(--lf-on-accent);min-height:48px;padding:12px 20px;cursor:pointer}
</style>
