import { isCompletedMatch, type MobileCalendar } from './calendar.ts';
import type { MatchWorkspace } from './match-workspace.ts';
import { isTrustedRoleHomeContext } from './role-home.ts';

export function recentCoachMatches(calendar: MobileCalendar | null, identityId: string, today: string) {
  if (!isTrustedRoleHomeContext(calendar, 'coach', identityId, null, today) || calendar.next_offset !== null) return [];
  return calendar.items.filter(item =>
    item.kind === 'match' && isCompletedMatch(item) && item.end_date <= today &&
    item.date.slice(0, 7) === calendar.month &&
    (item.organization_id === 'lefteria_fc' || item.organization_id === 'lefteria_fc_academy'))
    .toSorted((a,b) => b.date.localeCompare(a.date) || (b.start_time ?? '').localeCompare(a.start_time ?? '') ||
      a.title.localeCompare(b.title, 'el') || a.id.localeCompare(b.id))
    .slice(0, 3);
}

// The controller validates the workspace, including its match, organization, roster and statistics.
export function approvedCoachReport(workspace: MatchWorkspace) {
  if (!workspace.completed || workspace.roster_stale || workspace.state !== 'approved') return null;
  const names = new Map(workspace.roster.map(player => [player.player_id, player.name]));
  const players = workspace.statistics.map(row => ({ ...row, name: names.get(row.player_id)! }))
    .sort((a,b) => b.minutes_played - a.minutes_played || a.name.localeCompare(b.name, 'el') || a.player_id.localeCompare(b.player_id));
  const totals = players.reduce((sum, row) => ({
    minutes: sum.minutes + row.minutes_played, goals: sum.goals + row.goals, assists: sum.assists + row.assists
  }), { minutes: 0, goals: 0, assists: 0 });
  const present = workspace.timing.frozen ? workspace.timing.attendance_ids?.length ?? null : null;
  return { players, totals, present };
}
