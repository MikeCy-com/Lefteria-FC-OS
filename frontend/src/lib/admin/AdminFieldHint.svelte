<script lang="ts">
  let {label,text}:{label:string;text:string}=$props();
  const id=$props.id();
  let hovered=$state(false), focused=$state(false), pinned=$state(false), dismissed=$state(false);
  const visible=$derived(!dismissed&&(hovered||focused||pinned));
  function toggle(){if(pinned){pinned=false;dismissed=true;}else{pinned=true;dismissed=false;}}
  function dismiss(){pinned=false;dismissed=true;}
</script>
<span class="field-hint">
  <button type="button" class="field-hint-trigger" aria-label={'Βοήθεια: '+label}
    aria-expanded={visible} aria-describedby={id}
    onpointerenter={()=>{hovered=true;dismissed=false;}}
    onpointerleave={()=>{hovered=false;if(!focused)dismissed=false;}}
    onfocus={()=>{focused=true;dismissed=false;}}
    onblur={()=>{focused=false;pinned=false;dismissed=false;}}
    onclick={toggle}
    onkeydown={(event)=>{if(event.key==='Escape'){event.stopPropagation();dismiss();}}}>?</button>
  <span class="field-hint-popup" id={id} role="tooltip" hidden={!visible}>{text}</span>
</span>
<style>
  .field-hint{display:inline-flex;align-items:center;vertical-align:middle}
  .field-hint-trigger{display:inline-grid;place-items:center;min-height:32px;min-width:32px;padding:0;
    border:1px solid var(--admin-line);border-radius:50%;background:var(--admin-surface,var(--admin-surface));
    color:var(--admin-accent);font-weight:800;cursor:pointer}
  .field-hint-trigger:focus-visible{outline:2px solid var(--admin-accent-border);outline-offset:2px}
  .field-hint-popup{position:absolute;inset-inline-start:0;top:100%;z-index:10;
    width:min(100%,32rem);box-sizing:border-box;padding:10px 12px;border:1px solid var(--admin-line);
    border-radius:6px;background:var(--admin-surface,var(--admin-surface));color:var(--admin-text,var(--admin-text));
    box-shadow:0 8px 24px #0006;font-size:13px;font-weight:400;line-height:1.45}
  .field-hint-popup[hidden]{display:none}
  @media(pointer:coarse){.field-hint-trigger{min-width:44px;min-height:44px}}
</style>
