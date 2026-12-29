<script lang="ts">
  import {canvasDrag,slotAt,type CanvasDrag} from './canvas-drag';
  import {DEFAULT_BLOCK_LAYOUT,resolveWebsitePageLayout,validBlockLayout,type WebsiteBlock,type WebsiteBlockLayout,type WebsitePageLayout} from '../public/website-pages.ts';
  type Props={
    blocks:WebsiteBlock[];
    editable:boolean;
    locked:boolean;
    busy:boolean;
    maxBlocks?:number;
    pageLayout?:WebsitePageLayout;
    selected?:number|null;
    onLayout?:(index:number,layout:WebsiteBlockLayout)=>void;
    onLevel?:(index:number,level:2|3|4|5|6)=>void;
    onEdit:(index:number,text:string)=>void;
    onMove:(from:number,to:number)=>void;
    onInsert:(index:number,type:WebsiteBlock['type'])=>void;
    onSelect:(index:number)=>void;
  };
  let {blocks,editable,locked,busy,maxBlocks=40,pageLayout,selected=null,onLayout,onLevel,onEdit,onMove,onInsert,onSelect}:Props=$props();
  const resolvedPage=$derived(resolveWebsitePageLayout(pageLayout));
  const blockLayout=(block:WebsiteBlock)=>validBlockLayout(block.layout)&&block.layout?block.layout:DEFAULT_BLOCK_LAYOUT;
  function setLayout(index:number,key:keyof WebsiteBlockLayout,value:number|string){
    const block=blocks[index];if(!block||!onLayout||!editable||locked||busy)return;
    const next={...blockLayout(block),[key]:value} as WebsiteBlockLayout;
    if(validBlockLayout(next))onLayout(index,next);
  }
  let drag=$state<{kind:'reorder';index:number}|{kind:'insert';type:WebsiteBlock['type']}|null>(null);
  let hover=$state<number|null>(null);
  const types: {kind:WebsiteBlock['type'];label:string}[]=[
    {kind:'heading',label:'Τίτλος'},
    {kind:'paragraph',label:'Κείμενο'},
    {kind:'image',label:'Εικόνα'},
    {kind:'button',label:'Κουμπί'}
  ];
  function choose(index:number){
    onSelect(index);
  }
  function validImage(value:string|null):string|null{
    if(!value||value.length>2048||value.includes('\\'))return null;
    if(value.startsWith('/')&&!value.startsWith('//'))return value;
    try{const parsed=new URL(value);return parsed.protocol==='https:'?value:null;}catch{return null;}
  }
  function start(event:DragEvent,index:number){
    if(!editable||locked||busy){event.preventDefault();return;}
    drag={kind:'reorder',index};
    if(event.dataTransfer){
      event.dataTransfer.effectAllowed='move';
      event.dataTransfer.setData('text/plain','lf-cms-block');
    }
  }
  function startInsert(event:DragEvent,type:WebsiteBlock['type']){
    if(!editable||locked||busy||blocks.length>=maxBlocks){event.preventDefault();return;}
    drag={kind:'insert',type};
    if(event.dataTransfer){
      event.dataTransfer.effectAllowed='copy';
      event.dataTransfer.setData('text/plain','lf-cms-palette');
    }
  }
  function over(event:DragEvent,index:number){
    if(!drag||locked||busy||!editable)return;
    event.preventDefault();hover=index;
    if(event.dataTransfer)event.dataTransfer.dropEffect=drag.kind==='insert'?'copy':'move';
  }
  function drop(event:DragEvent,index:number){
    if(!drag||locked||busy||!editable)return;
    event.preventDefault();
    place(index);
  }
  function grip(operation:NonNullable<typeof drag>):CanvasDrag{
    return {
      start(){
        if(!editable||locked||busy||drag||operation.kind==='insert'&&blocks.length>=maxBlocks)return false;
        drag=operation;
        return true;
      },
      move(x,y,handle){hover=slotAt(handle,x,y);},
      end(commit){if(commit && hover!==null)place(hover);else end();}
    };
  }
  function place(index:number){
    const operation=drag;end();
    if(!operation||locked||busy||!editable||index<0||index>blocks.length)return;
    if(operation.kind==='insert'){
      if(blocks.length<maxBlocks)onInsert(index,operation.type);
    }else{
      const target=Math.min(index,blocks.length-1);
      if(operation.index!==target)onMove(operation.index,target);
    }
  }
  function end(){drag=null;hover=null;}
</script>

<div data-sort-surface class="visual-workspace" data-testid="website-visual-canvas">
  {#if editable&&!locked}
    <div class="visual-palette" role="group" aria-label="Ενότητες περιεχομένου">
      {#each types as tool (tool.kind)}
        <button type="button" draggable={!busy&&blocks.length<maxBlocks} disabled={busy||blocks.length>=maxBlocks}
          use:canvasDrag={grip({kind:'insert',type:tool.kind})}
          ondragstart={event=>startInsert(event,tool.kind)} ondragend={end}
          onclick={()=>onInsert(selected===null?blocks.length:Math.min(selected+1,blocks.length),tool.kind)}
          data-testid={'website-palette-'+tool.kind}>+ {tool.label}</button>
      {/each}
    </div>
  {/if}
<div class="visual-canvas"
  style={`--cms-max-width:${resolvedPage.max_width===95?'95%':resolvedPage.max_width+'px'};--cms-gap:${resolvedPage.gap}px;--cms-side:${resolvedPage.side_padding}px`}>
  {#each blocks as block,index (block)}
    <div class="visual-slot" data-drop-slot={index} data-width={blockLayout(block).width}
      role="group" aria-label={'Ενότητα '+(index+1)}
      style={`--cms-min-height:${blockLayout(block).min_height}px;--cms-mt:${blockLayout(block).margin_top}px;--cms-mb:${blockLayout(block).margin_bottom}px`}
      class:selected={selected===index}
      class:over={hover===index&&(drag?.kind==='insert'||drag?.index!==index)}
      ondragover={e=>over(e,index)} ondrop={e=>drop(e,index)}
      data-testid="website-visual-section">
      {#if editable&&!locked}
        <div class="visual-insert-row">
          <span>+ Ενότητα εδώ</span>
          {#each types as kind (kind.kind)}
            <button type="button" disabled={busy||blocks.length>=maxBlocks}
              onclick={()=>onInsert(index,kind.kind)}
              aria-label={'Προσθήκη '+kind.label+' πριν από την ενότητα '+(index+1)}>+ {kind.label}</button>
          {/each}
        </div>
      {/if}
      <div class="visual-block">
        <div class="visual-tools">
          <button type="button" class="visual-select"
            aria-pressed={selected===index} onclick={()=>choose(index)}>
            {block.type==='heading'?'Τίτλος':block.type==='paragraph'?'Κείμενο':block.type==='image'?'Εικόνα':'Κουμπί'} · {index+1}
          </button>
          {#if editable&&!locked}
            <div class="visual-reorder" role="group" aria-label="Μετακίνηση ενότητας">
              <button type="button" title="Πάνω" aria-label="Μετακίνηση ενότητας προς τα πάνω"
                disabled={busy||index===0} onclick={()=>onMove(index,index-1)}>↑</button>
              <button type="button" title="Κάτω" aria-label="Μετακίνηση ενότητας προς τα κάτω"
                disabled={busy||index===blocks.length-1} onclick={()=>onMove(index,index+1)}>↓</button>
              <button type="button" draggable={!busy} class="visual-grip"
                use:canvasDrag={grip({kind:'reorder',index})}
                disabled={busy} ondragstart={e=>start(e,index)} ondragend={end}
                aria-label={'Σύρετε την ενότητα '+(index+1)} title="Σύρετε για μετακίνηση">⠿</button>
            </div>
          {/if}
        </div>
        {#if editable&&!locked&&!busy&&selected===index&&block.type==='heading'&&onLevel}
          <label class="visual-heading-level">Σημασιολογικό επίπεδο τίτλου
            <select data-testid="canvas-heading-level" value={block.level??2}
              onchange={e=>onLevel(index,Number(e.currentTarget.value) as 2|3|4|5|6)}>
              {#each [2,3,4,5,6] as level}<option value={level}>H{level}</option>{/each}
            </select>
          </label>
        {/if}
        {#if editable&&!locked&&!busy&&selected===index&&onLayout}
          <div class="visual-layout-controls" data-testid="cms-block-layout-controls">
            <label>Πλάτος
              <select value={blockLayout(block).width}
                onchange={e=>setLayout(index,'width',e.currentTarget.value)}>
                <option value="full">1/1</option><option value="half">1/2</option><option value="third">1/3</option>
              </select>
            </label>
            <label>Ελάχιστο ύψος
              <select value={blockLayout(block).min_height}
                onchange={e=>setLayout(index,'min_height',Number(e.currentTarget.value))}>
                {#each [0,120,240,360,480] as size}<option value={size}>{size===0?'Αυτόματο':size+' px'}</option>{/each}
              </select>
            </label>
            <label>Πάνω περιθώριο
              <select value={blockLayout(block).margin_top}
                onchange={e=>setLayout(index,'margin_top',Number(e.currentTarget.value))}>
                {#each [0,8,16,24,32,48,64] as size}<option value={size}>{size} px</option>{/each}
              </select>
            </label>
            <label>Κάτω περιθώριο
              <select value={blockLayout(block).margin_bottom}
                onchange={e=>setLayout(index,'margin_bottom',Number(e.currentTarget.value))}>
                {#each [0,8,16,24,32,48,64] as size}<option value={size}>{size} px</option>{/each}
              </select>
            </label>
          </div>
        {/if}
        {#if editable&&!busy&&selected===index&&(block.type==='paragraph'||block.type==='heading')}
          <label class="visual-edit-label" for={'visual-text-'+index}>Επεξεργασία κειμένου πάνω στον καμβά
            <textarea id={'visual-text-'+index} rows={block.type==='heading'?2:5}
              maxlength={locked&&block.type==='heading'?180:5000} value={block.text}
              placeholder={block.type==='heading'?'Τίτλος ενότητας':'Κείμενο ενότητας'}
              oninput={e=>onEdit(index,e.currentTarget.value)} data-testid="website-visual-inline-text"></textarea>
          </label>
        {:else if block.type==='heading'}
          <button type="button" class="visual-heading" onclick={()=>choose(index)}>{block.text||'Τίτλος ενότητας'}</button>
        {:else if block.type==='paragraph'}
          <button type="button" class="visual-paragraph" onclick={()=>choose(index)}>{block.text||'Κείμενο ενότητας'}</button>
        {:else if block.type==='image'}
          {#if validImage(block.url)}
            <button type="button" class="visual-image" onclick={()=>choose(index)}
              aria-label={'Επεξεργασία εικόνας: '+block.text}>
              <img src={validImage(block.url)??''} alt={block.text} loading="lazy"/>
            </button>
          {:else}
            <button type="button" class="visual-placeholder" onclick={()=>choose(index)}>Επιλέξτε εικόνα από την βιβλιοθήκη</button>
          {/if}
        {:else}
          <button type="button" class="visual-button" onclick={()=>choose(index)}>{block.text||'Κουμπί'}</button>
        {/if}
      </div>
    </div>
  {/each}
  {#if editable&&!locked}
    <div class="visual-insert-row last" data-drop-slot={blocks.length} class:over={hover===blocks.length} data-testid="website-canvas-append"
      role="group" aria-label="Προσθήκη στο τέλος"
      ondragover={event=>over(event,blocks.length)} ondrop={event=>drop(event,blocks.length)}>
      Σύρετε εδώ για προσθήκη ή μετακίνηση στο τέλος
    </div>
  {/if}
</div>
</div>

<style>
.visual-workspace { min-width:0; }
.visual-palette {
  display:flex;flex-wrap:wrap;gap:5px;padding:9px 10px;margin-block-end:8px;border-block:1px solid var(--admin-line);
  background:var(--admin-rail);color:var(--admin-text);
}
.visual-palette button,.visual-insert-row button,.visual-tools button {
  color:var(--admin-text);border:1px solid var(--admin-line);border-radius:5px;background:var(--admin-soft);
  min-height:44px;padding:6px 9px;font-size:.79rem;
}
.visual-palette button[draggable='true'],.visual-grip { cursor:grab;touch-action:none;user-select:none; }
.visual-palette button[draggable='true']:active,.visual-grip:active { cursor:grabbing; }
.visual-canvas {
  display:grid;grid-template-columns:repeat(6,minmax(0,1fr));gap:var(--cms-gap);
  width:100%;max-width:var(--cms-max-width);padding-inline:min(var(--cms-side),5%);margin-inline:auto;
}
.visual-slot {
  grid-column:span 6;min-width:0;min-height:var(--cms-min-height);
  margin-block:var(--cms-mt) var(--cms-mb);border:1px solid var(--admin-line);border-radius:6px;
}
.visual-slot[data-width='half'] { grid-column:span 3; }
.visual-slot[data-width='third'] { grid-column:span 2; }
@container cms-preview (width < 650px) {
  .visual-canvas { grid-template-columns:minmax(0,1fr); }
  .visual-slot,.visual-slot[data-width] { grid-column:span 1; }
}
.visual-slot.selected { border-color:var(--admin-accent-border); }
.visual-slot.over,.visual-insert-row.last.over { outline:2px dashed var(--admin-gold);outline-offset:2px; }
.visual-block { display:grid;gap:8px;min-width:0;padding:10px; }
.visual-tools { display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:5px; }
.visual-reorder { display:flex;flex-wrap:wrap;gap:3px; }
.visual-tools .visual-select[aria-pressed='true'] { background:var(--admin-tint);border-color:var(--admin-accent-border);color:var(--admin-gold); }
.visual-layout-controls { display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,8.5rem),1fr));gap:6px; }
.visual-edit-label,.visual-heading-level,.visual-layout-controls label {
  display:grid;gap:4px;min-width:0;font-size:.78rem;color:var(--admin-muted);
}
.visual-edit-label textarea,.visual-layout-controls select,.visual-heading-level select {
  max-width:100%;min-width:0;background:var(--admin-rail);color:var(--admin-text);border-color:var(--admin-border);
}
.visual-heading,.visual-paragraph,.visual-image {
  min-width:0;padding:5px;border:0;text-align:start;white-space:pre-wrap;overflow-wrap:anywhere;cursor:pointer;
  background:transparent;color:inherit;
}
.visual-heading { font:var(--lf-h2-weight,850) var(--lf-h2-desktop,clamp(1.55rem,4vw,2.65rem))/var(--lf-h2-line,1.14) var(--lf-h2-family,'Fira Sans',sans-serif); }
.visual-paragraph { font-weight:400; }
.visual-image img { display:block;max-width:100%;max-height:440px;object-fit:contain; }
.visual-button {
  justify-self:start;min-height:44px;padding:8px 14px;border:0;
  background:var(--lf-color-accent,var(--admin-gold));color:var(--lf-color-on-accent,var(--admin-ink));
}
.visual-placeholder { border:1px dashed var(--admin-border);background:var(--admin-rail);color:var(--admin-muted); }
.visual-insert-row {
  display:flex;flex-wrap:wrap;align-items:center;gap:5px;
  padding:6px;border-block-end:1px dashed var(--admin-line);font-size:.75rem;color:var(--admin-muted);
  background:var(--admin-rail);
}
.visual-insert-row span { min-width:100%; }
.visual-insert-row.last { grid-column:1/-1;justify-content:center;min-height:45px;border:1px dashed var(--admin-border);border-radius:6px; }
</style>
