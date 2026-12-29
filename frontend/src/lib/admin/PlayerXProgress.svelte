<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import {schoolProgress,type SchoolProgress} from './playerx-panel.ts';
  let {onExpired}:{onExpired:()=>void}=$props();
  let result=$state<SchoolProgress|null>(null);
  let busy=$state(true);
  let request:AbortController|undefined;
  const fields=[
    ['learners','Μαθητές σε πρόγραμμα'],['assigned_units','Αναθέσεις'],
    ['completed_lessons','Ολοκληρωμένα μαθήματα'],['assessments','Αξιολογήσεις']
  ] as const;
  async function refresh(){
    request?.abort();
    const current=request=new AbortController();
    busy=true;result=null;
    try{
      const api=createApiClient({baseUrl:location.origin});
      const {response,data}=await api.GET('/api/admin/hub/playerx-progress',{
        params:{query:{organization_id:'lefteria_fc_academy'}},redirect:'error',
        credentials:'same-origin',cache:'no-store',signal:AbortSignal.any([current.signal,AbortSignal.timeout(12000)])
      });
      if(current.signal.aborted)return;
      if(response.status===401){onExpired();return;}
      if(!response.ok)return;
      const verified=schoolProgress(data);
      if(!current.signal.aborted)result=verified;
    }catch{ /* The school stays usable while the totals are unavailable. */ }
    finally{if(!current.signal.aborted)busy=false;}
  }
  onMount(()=>{void refresh();return()=>request?.abort();});
</script>

<section aria-label="Πρόοδος Ακαδημίας" aria-busy={busy}>
  {#if busy}<p role="status">Φόρτωση προόδου…</p>
  {:else if result}
    <dl>{#each fields as [key,label]}
      <div><dt>{label}</dt><dd>{result[key].toLocaleString('el-CY')}</dd></div>
    {/each}</dl>
  {:else}<p role="status">Η πρόοδος δεν είναι διαθέσιμη. <button type="button" onclick={refresh}>Δοκιμή ξανά</button></p>{/if}
</section>
<style>
  section{margin:16px 0}
  dl{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:1px;margin:0;background:var(--admin-line);border:1px solid var(--admin-line)}
  div{display:flex;flex-direction:column-reverse;justify-content:flex-end;gap:6px;padding:16px;background:var(--admin-surface)}
  dt{font-size:.9375rem;color:var(--admin-muted);overflow-wrap:anywhere}
  dd{margin:0;color:var(--admin-gold);font:800 1.65rem/1 var(--admin-display)}
  button{min-height:44px;background:transparent;color:var(--admin-gold);border:none;cursor:pointer}
  @media(max-width:767px){dl{grid-template-columns:repeat(2,minmax(0,1fr))}}
</style>
