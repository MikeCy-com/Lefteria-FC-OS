<script lang="ts">
  import Icon from './PublicIcon.svelte';
  let {footer=false,compact=false}:{footer?:boolean;compact?:boolean}=$props();
</script>

<a href="/app/open" data-sveltekit-reload rel="external" class="public-app-open" class:footer-app-open={footer}
  data-testid="official-app-open">
  <Icon name="phone" size={20}/>{compact?'Άνοιγμα εφαρμογής':'Άνοιγμα εφαρμογής ΛΕΥΤΕΡΙΑ FC'}
</a>
{#if footer}<a href="/app" class="public-app-browser" data-testid="official-app-browser">Συνέχεια στον ιστό</a>{/if}
<style>
  .public-app-open,.public-app-browser{min-height:48px;display:inline-flex;align-items:center;justify-content:center;gap:8px;
    font-weight:700;color:var(--lf-color-accent,var(--club-accent));padding:12px 16px;text-decoration:none}
  .public-app-open{border:1px solid currentColor}
  .public-app-open.footer-app-open{width:100%}
</style>
