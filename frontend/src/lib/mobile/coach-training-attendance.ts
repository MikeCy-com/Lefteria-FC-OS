export type CoachTrainingAttendance = {
  sessions: number;
  present: number;
  absent: number;
  percentage: number | null;
};

const nonNegativeCount = (value: unknown): value is number =>
  typeof value === 'number' && Number.isSafeInteger(value) && value >= 0;

export function parseCoachTrainingAttendance(value: unknown, month: string): CoachTrainingAttendance | null {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return null;
  const fields = value as Record<string, unknown>;
  if (Object.keys(fields).sort().join(',') !== 'absent,month,organization_id,present,sessions_with_marks' ||
    fields.month !== month || fields.organization_id !== 'lefteria_fc_academy') return null;
  const { sessions_with_marks: sessions, present, absent } = fields;
  if (!nonNegativeCount(sessions) || !nonNegativeCount(present) || !nonNegativeCount(absent)) return null;
  const marked = present + absent;
  if (!Number.isSafeInteger(marked) || sessions > marked || (sessions === 0 && marked > 0)) return null;
  return { sessions, present, absent, percentage: marked ? Math.round(present / marked * 100) : null };
}
