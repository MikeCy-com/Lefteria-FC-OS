<script lang="ts" generics="T">
  import type {Snippet} from 'svelte';
  import AdminListControls from './AdminListControls.svelte';
  import {orderRecords,type ListOrder} from './records-table.ts';

  // The caller keeps its full verified collection for balances, limits and commands.
  let {rows,label,searchLabel,statusLabel,text,orders,filters,disabled=false,children}:{
    rows:readonly T[];label:string;searchLabel:string;statusLabel:string;
    text:(row:T)=>string;orders:readonly ListOrder<T>[];
    filters:readonly {label:string;matches:(row:T)=>boolean}[];
    disabled?:boolean;children:Snippet<[T[]]>;
  }=$props();
  let query=$state(''),status=$state(-1),order=$state(-1);
  const subset=$derived(filters[status]?rows.filter(filters[status].matches):rows);
  const visible=$derived(orderRecords(subset,orders[order],query,text));
</script>

<div class="list">
  <AdminListControls {label} {searchLabel} {orders} {disabled} bind:query bind:order
    filtered={status!==-1} reset={()=>status=-1}>
    <label>{statusLabel}
      <select bind:value={status} {disabled}>
        <option value={-1}>Όλα ({rows.length})</option>
        {#each filters as filter,index}
          <option value={index}>{filter.label} ({rows.filter(filter.matches).length})</option>
        {/each}
      </select>
    </label>
  </AdminListControls>
  <div role="status">{visible.length?'Εμφάνιση '+visible.length+' από '+rows.length:'Δεν βρέθηκαν αποτελέσματα με αυτά τα φίλτρα.'}</div>
  {#if visible.length}{@render children(visible)}{/if}
</div>

<style>
  .list{display:grid;grid-template-columns:minmax(0,1fr);gap:10px;min-width:0}
  [role=status]{color:var(--admin-muted);font-size:.875rem}
</style>
