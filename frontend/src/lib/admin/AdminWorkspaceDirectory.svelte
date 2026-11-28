<script lang="ts">
  import type {WebAdminSession} from './controller.ts';
  import {workspaceDirectoryFor} from './workspace-directory.ts';
  let {user}:{user:WebAdminSession['user']}=$props();
  let query=$state('');
  const areas=$derived(workspaceDirectoryFor(user));
  const normalize=(text:string)=>text.normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLocaleLowerCase('el-CY');
  const filtered=$derived(areas.map(area=>({...area,links:area.links.filter(link=>normalize(area.name+' '+link.name).includes(normalize(query.trim())))})).filter(area=>area.links.length));
</script>
{#if areas.length}
<section class="admin-panel workspace-directory" data-testid="admin-workspace-directory">
  <h2>Όλες οι διαθέσιμες λειτουργίες</h2>
  <p class="admin-muted">Άμεση πρόσβαση στις υλοποιημένες λειτουργίες του λογαριασμού σας. Οι επιμέρους αναθέσεις ελέγχονται στο άνοιγμα της εργασίας.</p>
  <label>Αναζήτηση λειτουργίας <input type="search" bind:value={query} maxlength="100" placeholder="π.χ. τιμολόγια, POS, παίκτες"/></label>
  <div class="workspace-directory-grid">
    {#each filtered as area (area.id)}
      <section class="workspace-directory-area"><h3>{area.name}</h3>
        {#each area.links as link (link.id)}<a href={link.href} data-testid={'workspace-link-'+link.id}>{link.name} <span aria-hidden="true">›</span></a>{/each}
      </section>
    {:else}<p>Δεν βρέθηκε διαθέσιμη λειτουργία.</p>{/each}
  </div>
</section>
{/if}
<style>
.workspace-directory{margin:18px 0;display:grid;gap:14px}
.workspace-directory h2,.workspace-directory h3,.workspace-directory p{margin:0}
.workspace-directory label{display:grid;gap:6px;max-width:480px}
.workspace-directory-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,240px),1fr));gap:12px}
.workspace-directory-area{border:1px solid var(--admin-line);border-radius:8px;padding:12px;display:grid;gap:8px;align-content:start}
.workspace-directory-area a{display:flex;align-items:center;justify-content:space-between;gap:8px;min-height:44px;text-decoration:none;padding:6px 8px;border-radius:4px;color:inherit}
.workspace-directory-area a:hover,.workspace-directory-area a:focus-visible{outline:1px solid var(--admin-gold);color:var(--admin-gold)}
</style>
