<script lang="ts">
  import {onDestroy,tick,untrack} from 'svelte';
  import PublicIcon from '../public/PublicIcon.svelte';
  import ContextHint from '../ui/ContextHint.svelte';
  import type {PublicIconName} from '../public/icon-types.ts';
  import {lockPageScroll} from '../public/dialog-scroll.ts';
  import type {WorkspaceArea} from './workspace-directory.ts';
  import {searchWorkspaceDirectory,workspaceLinkCurrent,workspaceLinkReload} from './workspace-navigation.ts';

  let {areas,location,contextKey,busy=false,onOpen}:{
    areas:readonly WorkspaceArea[];location:string;contextKey:string;busy?:boolean;onOpen?:()=>void;
  }=$props();
  const id=$props.id();
  let dialog=$state<HTMLDialogElement>();
  let input=$state<HTMLInputElement>();
  let trigger=$state<HTMLButtonElement>();
  let opened=$state(false);
  let query=$state('');
  let returnFocus:HTMLElement|null=null;
  let releaseScroll:(()=>void)|undefined;
  let previousContext:string|undefined;
  let areaId=$state('');
  const matchingAreas=$derived(areaId ? areas.filter(area=>area.id===areaId) : areas);
  const filtered=$derived(searchWorkspaceDirectory(matchingAreas,query));
  const resultCount=$derived(filtered.reduce((count,area)=>count+area.links.length,0));
  const icons:Record<string,PublicIconName>={crm:'users',football:'academy',marketing:'news',education:'academy',app:'phone',finance:'scale',pos:'bag',management:'lock'};

  function release(restore=true) {
    opened=false;
    query='';areaId='';
    releaseScroll?.();releaseScroll=undefined;
    const target=returnFocus;returnFocus=null;
    if(restore&&target?.isConnected)target.focus({preventScroll:true});
  }
  function close(restore=true) {
    if(!restore)returnFocus=null;
    dialog?.close();
    release(restore);
  }
  async function open() {
    if(busy||!dialog||dialog.open||opened)return;
    const openingContext=contextKey;
    onOpen?.();
    returnFocus=document.activeElement instanceof HTMLElement?document.activeElement:trigger??null;
    query='';opened=true;
    await tick();
    if(busy||!opened||contextKey!==openingContext||!dialog?.isConnected){release(false);return;}
    dialog.showModal();releaseScroll=lockPageScroll(document);
    input?.focus({preventScroll:true});
  }
  $effect(()=>{
    const key=contextKey;
    if(key!==previousContext){previousContext=key;untrack(()=>close(false));}
  });
  $effect(()=>{if(busy)untrack(()=>close(false));});
  onDestroy(()=>release(false));

  function shortcut(event:KeyboardEvent) {
    if(event.defaultPrevented||event.repeat||!(event.ctrlKey||event.metaKey)||event.altKey||event.shiftKey||event.code!=='KeyK')return;
    if(event.target instanceof HTMLElement&&event.target.closest('input,textarea,select,[contenteditable="true"],[role="textbox"]'))return;
    // A field editor or another modal keeps ownership of its keyboard session.
    if(document.querySelector('dialog[open]'))return;
    event.preventDefault();void open();
  }
  function moveResult(event:KeyboardEvent) {
    if(event.key==='Escape'&&!event.isComposing){event.preventDefault();event.stopPropagation();close();return;}
    if(!['ArrowDown','ArrowUp','Home','End'].includes(event.key)||event.altKey||event.ctrlKey||event.metaKey||event.shiftKey)return;
    const results=[...(dialog?.querySelectorAll<HTMLAnchorElement>('[data-tool-result]')??[])];
    const current=results.indexOf(document.activeElement as HTMLAnchorElement);
    if(event.target===input&&!['ArrowDown','ArrowUp'].includes(event.key))return;
    if(event.target!==input&&current<0)return;
    if(!results.length)return;
    event.preventDefault();
    const index=event.key==='Home'?0:event.key==='End'?results.length-1:
      event.key==='ArrowDown'?(current+1)%results.length:current<=0?results.length-1:current-1;
    results[index]?.focus();
  }
  function clear(){query='';input?.focus({preventScroll:true});}
  function resetSearch(){areaId='';clear();}
  function follow(event:MouseEvent) {
    if(event.button===0&&!event.ctrlKey&&!event.metaKey&&!event.shiftKey&&!event.altKey)close();
  }
  function backdrop(event:MouseEvent) {
    if(!dialog||event.target!==dialog)return;
    const box=dialog.getBoundingClientRect();
    if(event.clientX<box.left||event.clientX>box.right||event.clientY<box.top||event.clientY>box.bottom)close();
  }
</script>

<svelte:window onkeydown={shortcut}/>

<button bind:this={trigger} type="button" class="admin-tool-search-trigger" disabled={busy}
  aria-label="Αναζήτηση εργαλείων" aria-haspopup="dialog" aria-controls={`${id}-dialog`} aria-expanded={opened}
  onclick={()=>void open()} data-testid="admin-tool-search-trigger">
  <PublicIcon name="search" size={18}/><span>Βρες εργαλείο</span><kbd aria-hidden="true">Ctrl K</kbd>
</button>

<dialog bind:this={dialog} id={`${id}-dialog`} class="admin-tool-search" aria-labelledby={`${id}-title`}
  onclose={()=>{if(!dialog?.open)release();}} oncancel={event=>{event.preventDefault();close();}} onclick={backdrop} onkeydown={moveResult}
  data-testid="admin-tool-search-dialog">
  {#if opened}
    <header class="admin-tool-search-heading">
      <h2 id={`${id}-title`}>Εργαλεία διαχείρισης</h2>
      <ContextHint label="Αναζήτηση εργαλείων" context={contextKey}>
        Γράψε μια λέξη ή διάλεξε ενότητα.
        <span class="tool-keys"><kbd>↑</kbd><kbd>↓</kbd> Επιλογή εργαλείου</span>
        <span class="tool-keys"><kbd>Enter</kbd> Άνοιγμα</span>
        <span class="tool-keys"><kbd>Esc</kbd> Κλείσιμο</span>
      </ContextHint>
      <button type="button" class="admin-tool-search-close" aria-label="Κλείσιμο αναζήτησης" onclick={()=>close()}><PublicIcon name="close" size={20}/></button>
    </header>
    <label class="tool-prompt" for={id+'-query'}>Αναζήτηση εργαλείων</label>
    <div class="admin-tool-search-field">
      <PublicIcon name="search" size={22}/>
      <input id={id+'-query'} bind:this={input} bind:value={query} type="search" maxlength="100" autocomplete="off" spellcheck="false"
        aria-label="Αναζήτηση εργαλείων" aria-describedby={`${id}-count`} placeholder="π.χ. Ρόστερ" data-testid="admin-tool-search-input"/>
      {#if query}<button type="button" aria-label="Καθαρισμός αναζήτησης" onclick={clear}><PublicIcon name="close" size={17}/></button>{/if}
    </div>
    <div class="tool-filter">
      {#if areas.length>1}
        <label>Ενότητα εργαλείων
        <select bind:value={areaId} aria-label="Ενότητα εργαλείων" data-testid="admin-search-area">
          <option value="">Όλες οι ενότητες</option>
          {#each areas as area (area.id)}<option value={area.id}>{area.name}</option>{/each}
        </select>
        </label>
      {/if}
      <p id={`${id}-count`} class="admin-tool-search-count" role="status">{resultCount} {query.trim()?(resultCount===1?'αποτέλεσμα':'αποτελέσματα'):(resultCount===1?'εργαλείο':'εργαλεία')}</p>
    </div>
    <nav class="admin-tool-search-results" aria-label="Αποτελέσματα αναζήτησης εργαλείων" data-testid="admin-tool-search-results">
      {#each filtered as area (area.id)}
        <section aria-labelledby={`${id}-area-${area.id}`}>
          <h3 id={`${id}-area-${area.id}`}><PublicIcon name={icons[area.id]??'file'} size={16}/>{area.name}</h3>
          <ul>{#each area.links as link (link.id)}
            <li><a href={link.href} data-sveltekit-reload={workspaceLinkReload(link.href)||undefined}
              aria-current={workspaceLinkCurrent(link.href,location,areas)} onclick={follow}
              data-tool-result data-testid={`admin-tool-result-${link.id}`}>
              <span>{link.name}</span>
              {#if workspaceLinkCurrent(link.href,location,areas)==='page'}<small>Εδώ</small>{:else}<PublicIcon name="arrow" size={16}/>{/if}
            </a></li>
          {/each}</ul>
        </section>
      {:else}
        <div class="admin-tool-search-empty" data-testid="admin-tool-search-empty">
          <PublicIcon name="search" size={28}/>
          <h3>{query.trim()?'Δεν βρέθηκε εργαλείο':'Δεν υπάρχουν διαθέσιμα εργαλεία'}</h3>
          {#if !query.trim()}<p>Οι ενότητες εμφανίζονται σύμφωνα με την πρόσβασή σου.</p>{/if}
          {#if query.trim()}<button type="button" class="admin-secondary" onclick={resetSearch}>Όλα τα εργαλεία</button>{/if}
        </div>
      {/each}
    </nav>
  {/if}
</dialog>

<style>
  .admin-tool-search-trigger{display:inline-flex;align-items:center;gap:8px;min-height:44px;padding:7px 10px;border:1px solid var(--admin-line);background:var(--admin-surface);color:var(--admin-muted);font:500 .875rem/1.2 var(--admin-display);white-space:nowrap}
  .admin-tool-search-trigger :global(svg){color:var(--admin-gold)}
  kbd{font:500 .6875rem/1.2 var(--admin-type);border:1px solid var(--admin-line);border-radius:3px;padding:3px 4px;color:var(--admin-muted);background:var(--admin-canvas)}
  .admin-tool-search-trigger kbd{margin-inline-start:8px}
  .tool-keys{display:flex;align-items:center;gap:6px;margin-top:8px}
  .admin-tool-search{position:fixed;inset:0;width:min(42rem,calc(100vw - 32px));height:fit-content;max-width:none;max-height:calc(100dvh - 48px);margin:auto;padding:0;border:1px solid var(--admin-border);border-radius:12px;background:var(--admin-surface);color:var(--admin-text);box-shadow:0 24px 80px #000b}
  .admin-tool-search[open]{display:flex;flex-direction:column}
  .admin-tool-search::backdrop{background:rgb(0 0 0 / .7);backdrop-filter:blur(4px)}
  .admin-tool-search-heading{display:flex;align-items:center;justify-content:space-between;gap:10px;padding:10px 16px 6px}
  .admin-tool-search-heading h2{margin:0 auto 0 0;font:700 var(--club-section-size)/1.2 var(--admin-display)}
  .admin-tool-search-heading :global(button.lf-hint-trigger){width:44px;height:44px}
  .admin-tool-search-close{display:grid;place-items:center;flex:none;width:44px;height:44px;padding:0;border:1px solid var(--admin-line);background:var(--admin-canvas)}
  .admin-tool-search-field{display:flex;align-items:center;position:relative;isolation:isolate;gap:8px;margin:0 16px;padding:0 6px 0 10px}
  .admin-tool-search-field::before{content:'';position:absolute;inset:3px 0;z-index:-1;border:1px solid var(--admin-border);border-radius:var(--admin-radius);background:var(--admin-canvas)}
  .admin-tool-search-field:focus-within::before{border-color:var(--admin-gold);box-shadow:0 0 0 2px var(--admin-tint)}
  .admin-tool-search-field>:global(svg){flex:none;color:var(--admin-gold)}
  .admin-tool-search-field input{min-width:0;width:100%;height:44px;padding:4px 0;border:0;outline:0;background:transparent;font:500 1rem/1.3 var(--admin-display)}
  .admin-tool-search-field input::-webkit-search-cancel-button{appearance:none}
  .admin-tool-search-field button{display:grid;place-items:center;flex:none;width:44px;height:44px;padding:0;border:0;background:transparent;color:var(--admin-muted)}
  .tool-prompt{margin:0 16px}
  .tool-filter label{display:grid;min-width:0;gap:4px;flex:auto}
  .tool-filter{display:flex;align-items:end;gap:12px;padding:6px 16px 4px}
  .tool-filter select{flex:1;max-width:18rem;min-height:44px;font:550 .875rem/1.3 var(--admin-type);border-color:var(--admin-line)}
  .admin-tool-search-count{margin:0 0 0 auto;color:var(--admin-muted);font-size:.8125rem;white-space:nowrap}
  .admin-tool-search-results{min-height:0;max-height:26rem;overflow:auto;overscroll-behavior:contain;scrollbar-width:thin;padding:0 10px 12px}
  .admin-tool-search-results section+section{margin-top:12px}
  .admin-tool-search-results h3{display:flex;align-items:center;gap:8px;margin:0;padding:10px 10px 6px;color:var(--admin-muted);font:600 .75rem/1.3 var(--admin-display)}
  .admin-tool-search-results h3 :global(svg){color:var(--admin-gold);flex:none}
  .admin-tool-search-results ul{margin:0;padding:0;list-style:none}
  .admin-tool-search-results a{display:flex;align-items:center;justify-content:space-between;gap:12px;min-height:44px;padding:7px 10px;border-radius:6px;text-decoration:none;color:var(--admin-text);font:500 .9375rem/1.35 var(--admin-display)}
  .admin-tool-search-results a>span{min-width:0;overflow-wrap:anywhere}
  .admin-tool-search-results a>:global(svg){flex:none;color:var(--admin-muted)}
  .admin-tool-search-results a:hover,.admin-tool-search-results a:focus-visible{background:var(--admin-elevated);color:var(--admin-gold)}
  .admin-tool-search-results a:focus-visible{outline:2px solid var(--admin-gold);outline-offset:-2px}
  .admin-tool-search-results a[aria-current='page']{background:var(--admin-tint);color:var(--admin-gold)}
  .admin-tool-search-results small{flex:none;padding:3px 6px;border:1px solid var(--admin-accent-border);border-radius:3px;font-size:.6875rem}
  .admin-tool-search-empty{display:flex;flex-direction:column;align-items:center;gap:10px;padding:30px 16px 36px;text-align:center}
  .admin-tool-search-empty>:global(svg){color:var(--admin-muted)}
  .admin-tool-search-empty h3{padding:0;color:var(--admin-text);font-size:1.125rem}
  .admin-tool-search-empty p{max-width:34ch;margin:0;color:var(--admin-muted);font-size:.875rem}
  .admin-tool-search-empty button{margin-top:6px}
  @media(max-width:1279px){.admin-tool-search-trigger kbd{display:none}}
  @media(max-width:1023px){.admin-tool-search-trigger{width:44px;justify-content:center;padding:0}.admin-tool-search-trigger>span{display:none}}
  @media(max-width:600px){.admin-tool-search{inset:12px 0 auto;width:calc(100vw - 24px);max-height:calc(100dvh - 24px);margin:0 auto}.admin-tool-search-heading{padding:6px 12px;gap:4px}.admin-tool-search-field{margin:0 12px}.tool-filter{padding-inline:12px;gap:8px}.tool-filter select{font-size:1rem;padding-inline:5px;min-width:0}.admin-tool-search-count{font-size:.75rem}.admin-tool-search-results{max-height:calc(100dvh - 220px)}}
  @media(prefers-reduced-motion:no-preference){.admin-tool-search[open]{animation:tool-search-enter .16s ease-out}@keyframes tool-search-enter{from{opacity:0;transform:translateY(-8px)}to{opacity:1;transform:translateY(0)}}}
</style>
