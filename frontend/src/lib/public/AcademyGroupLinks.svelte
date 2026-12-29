<script lang="ts">
  import type { PublicGroup } from './types';
  import {groupPagePath} from './group-pages';
  let {group}:{group:PublicGroup}=$props();
</script>
<nav aria-label={'Ενότητες · '+group.name}>
  <a href={groupPagePath(group,'roster')}>Ρόστερ</a>
  <a href={groupPagePath(group,'training')}>Προπονήσεις</a>
  <a href={groupPagePath(group,'matches')}>Αγώνες</a>
</nav>
<style>
  nav{position:relative;z-index:2;display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.5fr) minmax(0,1fr);gap:1px;border-block:1px solid var(--lf-color-border);background:var(--lf-color-border)}
  a{display:grid;place-items:center;min-height:46px;text-align:center;padding:6px 4px;overflow-wrap:anywhere;text-decoration:none;font:700 16px/1.15 var(--club-display);background:var(--lf-color-surface);color:var(--lf-color-text)}
  a:is(:hover,:focus-visible){background:var(--lf-color-accent);color:var(--lf-color-on-accent)}
</style>
