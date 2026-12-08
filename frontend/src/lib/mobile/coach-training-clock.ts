export type TrainingClockStatus = 'ready' | 'running' | 'paused' | 'break' | 'finished';
export type TrainingClockAction = 'start' | 'pause' | 'resume' | 'next' | 'skip' | 'finish';
export type TrainingClockCommand = { action: 'read' } | { action: TrainingClockAction; version: number };
export interface TrainingClockStep { title: string; kind: 'drill' | 'recovery'; duration_seconds: number }
export interface TrainingClock {
  status: TrainingClockStatus; version: number; step: number; elapsed_seconds: number; steps: TrainingClockStep[];
}
const positive = (value: unknown): value is number => typeof value === 'number' && Number.isSafeInteger(value) && value > 0;
const record = (value: unknown): value is Record<string, unknown> => !!value && typeof value === 'object' && !Array.isArray(value);
export function isTrainingClock(raw: unknown): raw is TrainingClock {
  if (!record(raw) || !['ready','running','paused','break','finished'].includes(String(raw.status)) ||
      !positive(raw.version) || !Array.isArray(raw.steps) || raw.steps.length < 1 || raw.steps.length > 24 ||
      !raw.steps.every(s => record(s) && typeof s.title === 'string' && s.title.trim().length > 0 && s.title.length <= 180 &&
        (s.kind === 'drill' || s.kind === 'recovery') && positive(s.duration_seconds) && s.duration_seconds <= 7200)) return false;
  return typeof raw.step === 'number' && Number.isInteger(raw.step) && raw.step >= 0 && raw.step < raw.steps.length &&
    typeof raw.elapsed_seconds === 'number' && Number.isInteger(raw.elapsed_seconds) && raw.elapsed_seconds >= 0 &&
    raw.elapsed_seconds <= raw.steps[raw.step].duration_seconds;
}
