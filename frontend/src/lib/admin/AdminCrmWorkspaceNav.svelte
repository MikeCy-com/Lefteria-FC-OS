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
  const links=$derived([
    {id:'registrations',label:'Εγγραφές',href:'/admin/academy-office',allowed:live.has('registrations')},
    {id:'academy_players',label:'Παίκτες Ακαδημίας',href:'/admin/groups?organization_id=lefteria_fc_academy&view=players',allowed:live.has('groups')&&football.academyGroups&&hasAdminPermission(user.permissions,'academy:write')},
    {id:'first_team_players',label:'Παίκτες Πρώτης Ομάδας',href:'/admin/groups?organization_id=lefteria_fc&view=players',allowed:live.has('groups')&&football.firstTeamGroups&&user.role==='super_admin'&&hasAdminPermission(user.permissions,'teams:write')},
    {id:'archive',label:'Αρχείο αθλητών',href:academyArchiveHref,allowed:live.has('groups')&&football.academyGroups&&canOpenAcademyArchive(user,'lefteria_fc_academy')},
    {id:'leads',label:'Ενδιαφερόμενοι',href:'/admin/leads',allowed:live.has('leads')},
    {id:'referrals',label:'Συστάσεις',href:'/admin/referrals',allowed:live.has('referrals')}
  ].filter(link=>link.allowed&&(['leads','referrals'].includes(link.id)===marketing)));
</script>
{#if links.length>1}
  <nav class="crm-workspace-tabs admin-workspace-tabs" aria-label={marketing?'Marketing · Επαφές':'CRM · Παίκτες & εγγραφές'}
    data-testid={marketing?'admin-marketing-contact-tabs':'admin-unified-crm-tabs'}>
    {#each links as link (link.id)}
      <a href={link.href} data-sveltekit-reload aria-current={active===link.id?'page':undefined}>{link.label}</a>
    {/each}
  </nav>
{/if}
<style>
.crm-workspace-tabs{display:flex;flex-wrap:wrap;gap:6px;border-bottom:1px solid var(--admin-line);padding:10px 0;margin:6px 0 16px}
.crm-workspace-tabs a{display:inline-flex;align-items:center;min-height:44px;padding:8px 14px;border:1px solid var(--admin-line);border-radius:7px;text-decoration:none;color:inherit;font-weight:600}
.crm-workspace-tabs a[aria-current=page]{color:var(--admin-accent);border-color:var(--admin-accent-border)}
.crm-workspace-tabs a:focus-visible{outline:2px solid var(--admin-accent-border);outline-offset:2px}
</style>
