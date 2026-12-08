export type ScoreGuess = { home_score: number; away_score: number };
export type PredictionFixture = {
  fixture_id: string; organization_id: 'lefteria_fc'; home_team: string; away_team: string;
  match_date: string; match_time: string | null; venue: string | null; competition: string | null;
  locked: boolean; my_prediction: ScoreGuess | null;
};
type Ranking = { rank: number; name: string; points: number; predictions: number; exacts: number };
export type PredictionBoard = { leaderboard: Ranking[]; my_rank: number | null };

function record(value: unknown): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value);
}
function count(value: unknown): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value) && value >= 0;
}
function text(value: unknown): value is string {
  return typeof value === 'string' && value.trim().length > 0;
}
export function validScore(value: unknown): value is number {
  return count(value) && value <= 20;
}
function validGuess(value: unknown): value is ScoreGuess {
  return record(value) && validScore(value.home_score) && validScore(value.away_score);
}
export function readPredictionFixtures(value: unknown): PredictionFixture[] {
  if (!Array.isArray(value) || !value.every((row): row is PredictionFixture =>
    record(row) && text(row.fixture_id) && row.organization_id === 'lefteria_fc' &&
    text(row.home_team) && text(row.away_team) && text(row.match_date) && /^\d{4}-\d{2}-\d{2}$/.test(row.match_date) &&
    [row.match_time, row.venue, row.competition].every(field => field === null || typeof field === 'string') &&
    typeof row.locked === 'boolean' && (row.my_prediction === null || validGuess(row.my_prediction))) ||
    new Set(value.map(row => row.fixture_id)).size !== value.length) throw new Error('Μη έγκυρο πρόγραμμα προβλέψεων.');
  return value;
}
export function readPredictionBoard(value: unknown): PredictionBoard {
  if (!record(value) || !Array.isArray(value.leaderboard) || !value.leaderboard.every((row): row is Ranking =>
    record(row) && count(row.rank) && row.rank > 0 && text(row.name) && count(row.points) &&
    count(row.predictions) && count(row.exacts) && row.exacts <= row.predictions) ||
    !(value.my_rank === null || count(value.my_rank) && value.my_rank > 0)) throw new Error('Μη έγκυρη κατάταξη προβλέψεων.');
  return { leaderboard: value.leaderboard, my_rank: value.my_rank };
}
