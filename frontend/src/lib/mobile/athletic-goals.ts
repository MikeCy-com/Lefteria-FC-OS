import {isCalendarDate, type MobileCalendar} from './calendar.ts';

export type AthleticGoal = {
  id: string;
  title: string;
  status: 'active' | 'completed';
  progress: number;
  target_date: string | null;
};

export function isKnownClubPlayer(calendar: MobileCalendar | null, identityId: string, playerId?: string | null): boolean {
  return !!playerId && calendar?.role === 'player' && calendar.identity_id === identityId &&
    calendar.selected_player_id === playerId && calendar.organization_id === 'lefteria_fc' &&
    calendar.players.length === 1 && calendar.players[0].id === playerId &&
    calendar.players[0].organization_id === 'lefteria_fc';
}

const uuid = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i;

function exactRecord(value: unknown, keys: string): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value) &&
    Object.keys(value).sort().join(',') === keys;
}

export function memberAthleticGoals(value: unknown, identityId: string, playerId: string): AthleticGoal[] {
  if (!exactRecord(value, 'goals,identity_id,organization_id,player_id') ||
    value.identity_id !== identityId || value.player_id !== playerId || value.organization_id !== 'lefteria_fc_academy' ||
    !Array.isArray(value.goals) || value.goals.length > 100) {
    throw new Error('Δεν επαληθεύτηκαν οι αθλητικοί στόχοι.');
  }
  const seen = new Set<string>();
  return value.goals.map((goal: unknown) => {
    if (!exactRecord(goal, 'id,progress,status,target_date,title') ||
      typeof goal.id !== 'string' || !uuid.test(goal.id) || seen.has(goal.id) ||
      typeof goal.title !== 'string' || !goal.title || goal.title.length > 200 || goal.title.trim() !== goal.title ||
      /[\x00-\x1f\x7f]/.test(goal.title) || typeof goal.progress !== 'number' ||
      !Number.isInteger(goal.progress) || goal.progress < 0 || goal.progress > 100 || goal.progress % 10 !== 0 ||
      (goal.status !== 'completed' && goal.status !== 'active') || (goal.status === 'completed') !== (goal.progress === 100) ||
      (goal.target_date !== null && !isCalendarDate(goal.target_date))) {
      throw new Error('Δεν επαληθεύτηκε ο αθλητικός στόχος.');
    }
    seen.add(goal.id);
    return {id:goal.id, title:goal.title, status:goal.status, progress:goal.progress, target_date:goal.target_date};
  });
}
