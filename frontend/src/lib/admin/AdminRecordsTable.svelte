<script lang="ts" generics="T">
  import type {Snippet} from 'svelte';
  import {matchRecords,recordsPage,type Column,type Facet} from './records-table.ts';

  let {title, rows, columns, searchLabel, text, facets=[], disabled=false, cell}:{
    title:string;
    rows:readonly T[];
    columns:readonly Column<T>[];
    searchLabel:string;
    text:(item:T)=>string;
    facets?:readonly Facet<T>[];
    disabled?:boolean;
    cell:Snippet<[T,number]>;
  }=$props();

  let query=$state(''),filters=$state<string[]>([]),order=$state(-1),descending=$state(false);
  let page=$state(0),size=$state<10|20|40>(10);
  let search=$state<HTMLInputElement>();
  const matches=$derived(matchRecords(rows,text,query,facets,filters,columns[order],descending));
  const result=$derived(recordsPage(matches,page,size));
  const changed=$derived(!!query||filters.some(Boolean)||order!==-1||page>0||size!==10);
  export function filterBy(value:string){
    if(disabled||!facets[0]?.values.some(([id])=>id===value))return;
    reset();
    filters=[value];
  }
  function reset(){
    if(disabled)return;
    query='';filters=[];order=-1;descending=false;size=10;page=0;
    search?.focus();
  }
  function sort(index:number){
    if(disabled||!columns[index]?.by)return;
    descending=order===index&&!descending;
    order=index;page=0;
  }
</script>

<section class="records" aria-label={title}>
  <div class="tools">
    <label class="search">{searchLabel}
      <input type="search" bind:this={search} bind:value={query} {disabled} autocomplete="off" maxlength="128" oninput={()=>page=0}/>
    </label>
    {#each facets as facet,i}
      <label>{facet.label}
        <select value={filters[i]??''} {disabled} onchange={event=>{filters[i]=event.currentTarget.value;page=0;}}>
          <option value="">Όλα</option>
          {#each facet.values as [value,label]}<option {value}>{label}</option>{/each}
        </select>
      </label>
    {/each}
    <button class="admin-secondary" type="button" disabled={disabled||!changed} onclick={reset}>Επαναφορά</button>
  </div>
  <div class="paging">
    <span role="status">{result.count?(result.offset+1)+'–'+(result.offset+result.items.length)+' από '+result.count:'Κανένα αποτέλεσμα'}
      {#if result.count!==rows.length} · Φορτωμένα {rows.length}{/if}</span>
    <div class="sort">
      <label>Ταξινόμηση
        <select bind:value={order} {disabled} onchange={()=>{descending=false;page=0;}}>
          <option value={-1}>Αρχική σειρά</option>
          {#each columns as column,i}
            {#if column.by}<option value={i}>{column.label}</option>{/if}
          {/each}
        </select>
      </label>
      <button class="admin-secondary" type="button" disabled={disabled||order<0}
        onclick={()=>{descending=!descending;page=0;}}>{descending?'Φθίνουσα ↓':'Αύξουσα ↑'}</button>
    </div>
    {#if rows.length>10}
      <label>Ανά σελίδα
        <select bind:value={size} {disabled} onchange={()=>page=0}>
          {#each [10,20,40] as n}<option value={n}>{n}</option>{/each}
        </select>
      </label>
      <div class="turns">
        <button type="button" class="admin-secondary" disabled={disabled||result.index===0}
          onclick={()=>page=result.index-1} aria-label="Προηγούμενη σελίδα">‹</button>
        <span>{result.index+1} / {result.last+1}</span>
        <button type="button" class="admin-secondary" disabled={disabled||result.index===result.last}
          onclick={()=>page=result.index+1} aria-label="Επόμενη σελίδα">›</button>
      </div>
    {/if}
  </div>
  {#if result.count}
    <table aria-label={title}>
      <thead>
        <tr>
          {#each columns as column,i}
            <th scope="col" aria-sort={order===i?(descending?'descending':'ascending'):undefined}>
              {#if column.by}
                <button type="button" {disabled} onclick={()=>sort(i)}>
                  {column.label} <span aria-hidden="true">{order===i?(descending?'↓':'↑'):'↕'}</span>
                </button>
              {:else}{column.label}{/if}
            </th>
          {/each}
        </tr>
      </thead>
      <tbody>
        {#each result.items as row}
          <tr>
            {#each columns as column,i}
              <td><span class="caption">{column.label}</span>
                <div>{@render cell(row,i)}</div>
              </td>
            {/each}
          </tr>
        {/each}
      </tbody>
    </table>
  {:else}
    <p>Δεν βρέθηκαν εγγραφές. Δοκίμασε άλλη αναζήτηση ή επανάφερε τα φίλτρα.</p>
  {/if}
</section>

<style>
  .records{container-type:inline-size;display:grid;grid-template-columns:minmax(0,1fr);gap:12px;min-width:0;margin-block:12px}
  .tools,.paging,.turns,.sort,.paging label{display:flex;align-items:center;gap:8px;flex-wrap:wrap}
  .tools,.sort{align-items:end;gap:var(--admin-field-gap)}
  .tools label,.sort label{display:grid;gap:var(--admin-label-gap);min-width:0;flex:1 1 9rem}
  .tools .search{flex:2 1 14rem}
  .records :is(input,select,button){min-width:0;min-height:44px;max-width:100%;font:inherit}
  .records input,.tools select,.sort select{width:100%}
  label,.paging,th,.caption{font-size:.875rem;line-height:1.35;color:var(--admin-muted)}
  .paging span[role=status]{margin-inline-end:auto;font-weight:600;color:var(--admin-text)}
  .turns button{min-width:44px;font-size:1.25rem}
  table{width:100%;table-layout:fixed;border-collapse:collapse;text-align:start}
  td,th{padding:10px 8px;vertical-align:middle;border-bottom:1px solid var(--admin-line);text-align:start;overflow-wrap:anywhere}
  th{padding-block:4px;background:var(--admin-elevated)}
  th button{width:100%;padding:0;text-align:start;color:inherit;background:transparent;border:0;cursor:pointer}
  th[aria-sort]{color:var(--admin-accent)}
  button:focus-visible{outline:2px solid var(--admin-accent);outline-offset:2px}
  tbody tr:focus-within{background:var(--admin-tint)}
  td{font-size:.9375rem;font-variant-numeric:tabular-nums}
  td div{min-width:0}
  .sort,.caption{display:none}
  @container(max-width:50rem){
    .sort{display:flex;flex:1 1 100%}
    table,tbody{display:grid;grid-template-columns:minmax(0,1fr);gap:10px}
    thead{display:none}
    tbody tr{display:grid;min-width:0;gap:8px;padding:12px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);background:var(--admin-canvas)}
    td{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,2fr);gap:10px;padding:0;border:0}
    .caption{display:block;color:var(--admin-muted)}
    .paging span[role=status]{flex-basis:100%}
    .turns{margin-inline-start:auto}
  }
  @container(max-width:25rem){
    .tools label,.tools button{flex:1 1 7rem}
    .tools .search{flex-basis:100%}
    td{grid-template-columns:minmax(0,1fr);gap:2px}
    .turns{margin-inline-start:0}
  }
</style>
