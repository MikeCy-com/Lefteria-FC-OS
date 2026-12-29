<script lang="ts">
  import type {WebAdminSession} from './controller.ts';
  import {adminSectionsFor} from './module-catalog.ts';
  import {footballNavigationFor} from './football-navigation.ts';
  import {hasAdminPermission} from './permissions.ts';
  import {academyArchiveHref,canOpenAcademyArchive} from './crm-archive-navigation.ts';
  let {user,active}:{user:WebAdminSession['user'];active:'registrations'|'leads'|'referrals'|'academy_players'|'first_team_players'|'archive'}=$props();
  const live=$derived(new Set(adminSectionsFor(user).flatMap(s=>s.modules).filter(m=>m.status==='live').map(m=>m.id)));
  const football=$derived(footballNavigationFor(user));
  const marketing=$derived(active==='leads'||active==='referrals');
  let width = $state<number>();
  let expanded = $state(false);
  const links=$derived([
    {id:'registrations',label:'Εγγραφές',href:'/admin/academy-office',allowed:live.has('registrations')},
    {id:'academy_players',label:'Παίκτες Ακαδημίας',href:'/admin/groups?organization_id=lefteria_fc_academy&view=players',allowed:live.has('groups')&&football.academyGroups&&hasAdminPermission(user.permissions,'academy:write')},
    {id:'first_team_players',label:'Παίκτες Πρώτης Ομάδας',href:'/admin/groups?organization_id=lefteria_fc&view=players',allowed:live.has('groups')&&football.firstTeamGroups&&user.role==='super_admin'&&hasAdminPermission(user.permissions,'teams:write')},
    {id:'archive',label:'Αρχείο αθλητών',href:academyArchiveHref,allowed:live.has('groups')&&football.academyGroups&&canOpenAcademyArchive(user,'lefteria_fc_academy')},
    {id:'leads',label:'Ενδιαφερόμενοι',href:'/admin/leads',allowed:live.has('leads')},
    {id:'referrals',label:'Συστάσεις',href:'/admin/referrals',allowed:live.has('referrals')}
  ].filter(link=>link.allowed&&(['leads','referrals'].includes(link.id)===marketing)));
  const compact = $derived(width !== undefined && width <= 760 && links.length > 2);
</script>
<svelte:window bind:innerWidth={width}/>
{#if links.length>1}
  <nav class="crm-workspace-tabs admin-workspace-tabs" aria-label={marketing?'Marketing · Επαφές':'CRM · Παίκτες & εγγραφές'}
    data-testid={marketing?'admin-marketing-contact-tabs':'admin-unified-crm-tabs'}>
    {#if compact}
      <button type="button" aria-expanded={expanded} onclick={()=>expanded=!expanded} data-testid="admin-crm-switcher">
        {expanded?'Κλείσιμο':'Άλλες ενότητες'} <span aria-hidden="true">{expanded?'−':'+'}</span>
      </button>
    {/if}
    {#each links as link (link.id)}
      {#if !compact || expanded || link.id===active}
        <a href={link.href} data-sveltekit-reload aria-current={active===link.id?'page':undefined}>{link.label}</a>
      {/if}
    {/each}
  </nav>
{/if}

<style>
  nav.admin-workspace-tabs {
    gap:0 6px;
    background:transparent;
    border:0;
    border-bottom:1px solid var(--admin-line);
    padding:0;
  }
  nav.admin-workspace-tabs a[aria-current="page"] {
    background:transparent;
    color:var(--admin-gold);
    box-shadow:inset 0 -3px var(--admin-gold);
  }
  @media(max-width: 760px) {
    nav.admin-workspace-tabs {
      display:grid;
      grid-template-columns:repeat(2,minmax(0,1fr));
      align-items:stretch;
      gap:4px;
    }
    nav.admin-workspace-tabs :is(a,button) { padding:5px 7px; text-align:center; }
    nav.admin-workspace-tabs a[aria-current="page"] { grid-row:1; grid-column:1; }
    nav.admin-workspace-tabs button { grid-row:1; grid-column:2; gap:9px; color:var(--admin-text); }
    nav.admin-workspace-tabs button span { color:var(--admin-gold); font-size:1.25rem; }
  }
</style>
