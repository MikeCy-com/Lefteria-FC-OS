import {recordedEvaluationFields, type EvaluationReadout} from './player-evaluation-fields.ts';

/** A view of already-authorized player evaluations, never a new assessment source. */
export type EvaluationHistorySource = EvaluationReadout & {
  id: string;
  revision: number;
  summary: string|null;
  notes: string|null;
  created_at: string;
};

export type EvaluationHistoryEntry<T extends EvaluationHistorySource = EvaluationHistorySource> = {
  evaluation: T;
  id: string;
  title: string;
  epoch: number|null;
  recordedDay: string|null;
  recordedLabel: string;
  scoreCount: number;
  narrativeCount: number;
};

export type EvaluationHistory<T extends EvaluationHistorySource = EvaluationHistorySource> = {
  entries: EvaluationHistoryEntry<T>[];
  visibleEntries: EvaluationHistoryEntry<T>[];
  total: number;
  filteredCount: number;
};

const recordingZone = 'Asia/Nicosia';
const dayFormatter = new Intl.DateTimeFormat('en-GB', {
  timeZone: recordingZone, year: 'numeric', month: '2-digit', day: '2-digit'
});
const labelFormatter = new Intl.DateTimeFormat('el-CY', {
  timeZone: recordingZone, year: 'numeric', month: '2-digit', day: '2-digit',
  hour: '2-digit', minute: '2-digit', hourCycle: 'h23'
});

function recordedEpoch(value: string): number|null {
  // The API records instants. A date without an offset cannot safely be
  // projected into a Cyprus calendar day; do not assume the browser's zone.
  const parts = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})(?:\.\d+)?(Z|[+-](\d{2}):(\d{2}))$/.exec(value);
  if (!parts) return null;
  const [year,month,day,hour,minute,second] = parts.slice(1,7).map(Number);
  const leap = year%4===0 && (year%100!==0 || year%400===0);
  const days = [31,leap?29:28,31,30,31,30,31,31,30,31,30,31];
  // Date.parse normalizes some impossible days, so validate the source date first.
  if (year<1 || month<1 || month>12 || day<1 || day>days[month-1] ||
      hour>23 || minute>59 || second>59 ||
      (parts[7]!=='Z' && (Number(parts[8])>23 || Number(parts[9])>59))) return null;
  const epoch = Date.parse(value);
  return Number.isFinite(epoch)?epoch:null;
}

function recordedDay(epoch: number): string {
  const parts = dayFormatter.formatToParts(epoch);
  const part = (type: Intl.DateTimeFormatPartTypes) => parts.find(item=>item.type===type)!.value;
  return part('year').padStart(4,'0')+'-'+part('month')+'-'+part('day');
}

function searchKey(value: string): string {
  return value.normalize('NFD').replace(/\p{M}/gu,'').toLocaleLowerCase('el-CY');
}

export function buildEvaluationHistory<T extends EvaluationHistorySource>(
  records: readonly T[], query='', day=''
): EvaluationHistory<T> {
  const entries = records.map(evaluation=>{
    const epoch = recordedEpoch(evaluation.created_at);
    const recorded = recordedEvaluationFields(evaluation);
    return {
      evaluation, id: evaluation.id, title: evaluation.summary?.trim()||'Αξιολόγηση', epoch,
      recordedDay: epoch===null?null:recordedDay(epoch),
      recordedLabel: epoch===null?'Μη διαθέσιμη ημερομηνία':labelFormatter.format(epoch),
      scoreCount: recorded.scores.reduce((count,group)=>count+group.fields.length,0),
      narrativeCount: recorded.narratives.length
    };
  }).sort((a,b)=>{
    if (a.epoch!==b.epoch) {
      if (a.epoch===null) return 1;
      if (b.epoch===null) return -1;
      return b.epoch-a.epoch;
    }
    return a.id<b.id?-1:a.id>b.id?1:0;
  });
  const term = searchKey(query.trim());
  const selectedDay = day.trim();
  const visibleEntries = entries.filter(entry=>
    (!selectedDay || entry.recordedDay===selectedDay) &&
    (!term || [entry.title,entry.evaluation.notes??''].some(value=>searchKey(value).includes(term)))
  );
  return {entries,visibleEntries,total:entries.length,filteredCount:visibleEntries.length};
}
