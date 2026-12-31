<script lang="ts">
  import type {Snippet} from 'svelte';
  let {label,query=$bindable(''),searchLabel,orders,order=$bindable(-1),disabled=false,resetLabel='Καθαρισμός',
    filtered=false,reset,change,children,max=96}:{
    label:string;query?:string;searchLabel?:string;orders:readonly {label:string}[];order:number;
    disabled?:boolean;filtered?:boolean;resetLabel?:string;reset:()=>void;change?:()=>void;children?:Snippet;max?:number;
  }=$props();
  let input=$state<HTMLInputElement>(),sort=$state<HTMLSelectElement>();
  function clear(){
    if(disabled)return;
    query='';order=-1;reset();
    (input??sort)?.focus();
  }
</script>

<div class="controls" role="group" aria-label={label}>
  {#if searchLabel}
    <label class="find">{searchLabel}
      <input type="search" bind:this={input} bind:value={query} {disabled} maxlength={max}
        autocomplete="off" spellcheck="false" oninput={()=>change?.()}/>
    </label>
  {/if}
  {@render children?.()}
  <label>Ταξινόμηση
    <select bind:this={sort} bind:value={order} {disabled} onchange={()=>change?.()}>
      <option value={-1}>Αρχική σειρά</option>
      {#each orders as item,index}<option value={index}>{item.label}</option>{/each}
    </select>
  </label>
  <button type="button" class="admin-secondary" disabled={disabled||(!query&&order===-1&&!filtered)}
    onclick={clear}>{resetLabel}</button>
</div>

<style>
  .controls{display:flex;flex-wrap:wrap;align-items:end;gap:var(--admin-field-gap);min-width:0}
  .controls :global(label){display:grid;min-width:0;gap:var(--admin-label-gap);flex:1 1 11rem;font-size:.875rem}
  .controls .find{flex:2 1 14rem}
  .controls input,.controls :global(select),button{
    width:100%;min-width:0;max-width:100%;min-height:44px;font:inherit;
    padding:9px 10px;border:1px solid var(--admin-line);border-radius:var(--admin-inner-radius);
    color:var(--admin-text);background:var(--admin-soft)
  }
  .controls button{width:auto;flex:0 1 auto;cursor:pointer;font-weight:600}
  button:disabled{opacity:.55;cursor:default}
  .controls :global(:focus-visible){outline:2px solid var(--admin-accent);outline-offset:2px}
  @media(max-width:540px){.controls button{width:100%}}
</style>
