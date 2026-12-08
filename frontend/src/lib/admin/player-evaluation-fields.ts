type FieldLabel = readonly [key: string, label: string];
type ScoreSection = 'technical' | 'tactical' | 'physical' | 'character';

export const evaluationScoreGroups: ReadonlyArray<{
  key: ScoreSection; label: string; fields: readonly FieldLabel[];
}> = [
  { key: 'technical', label: 'Τεχνική', fields: [
    ['passing', 'Πάσα'], ['shooting', 'Σουτ'], ['dribbling', 'Ντρίμπλα'],
    ['first_touch', 'Πρώτη επαφή'], ['ball_control', 'Έλεγχος μπάλας'],
    ['receiving', 'Υποδοχή μπάλας'], ['one_v_one_att', 'Επίθεση ένας εναντίον ενός'],
    ['one_v_one_def', 'Άμυνα ένας εναντίον ενός']
  ]},
  { key: 'tactical', label: 'Τακτική', fields: [
    ['positioning', 'Τοποθέτηση'], ['game_understanding', 'Κατανόηση παιχνιδιού'],
    ['awareness', 'Αντίληψη χώρου'], ['decision_making', 'Λήψη αποφάσεων'],
    ['communication', 'Επικοινωνία'], ['transition_play', 'Μεταβάσεις']
  ]},
  { key: 'physical', label: 'Φυσική κατάσταση', fields: [
    ['speed', 'Ταχύτητα'], ['agility', 'Ευκινησία'], ['balance', 'Ισορροπία'],
    ['coordination', 'Συντονισμός'], ['endurance', 'Αντοχή']
  ]},
  { key: 'character', label: 'Χαρακτήρας', fields: [
    ['respect', 'Σεβασμός'], ['discipline', 'Πειθαρχία'], ['teamwork', 'Ομαδικότητα'],
    ['confidence', 'Αυτοπεποίθηση'], ['responsibility', 'Υπευθυνότητα'], ['effort', 'Προσπάθεια'],
    ['coachability', 'Δεκτικότητα στην καθοδήγηση'], ['leadership', 'Ηγεσία'],
    ['resilience', 'Ψυχική ανθεκτικότητα']
  ]}
];

export const evaluationOverallFields: readonly FieldLabel[] = [
  ['strengths', 'Δυνατά σημεία'], ['areas_to_improve', 'Πεδία βελτίωσης'],
  ['current_focus', 'Τρέχουσα προτεραιότητα'], ['goal_3_month', 'Στόχος 3 μηνών'],
  ['goal_6_month', 'Στόχος 6 μηνών'], ['goal_12_month', 'Στόχος 12 μηνών']
];

type EvaluationFields = Record<ScoreSection, Record<string, number>> & { overall: Record<string, string> };
export type EvaluationReadout = Record<ScoreSection | 'overall', Record<string, unknown>>;

export function buildEvaluationFields(scores: Record<string,string>, narrative: Record<string,string>): EvaluationFields {
  const result: EvaluationFields = {technical: {}, tactical: {}, physical: {}, character: {}, overall: {}};
  for (const group of evaluationScoreGroups) {
    for (const [key, label] of group.fields) {
      const raw = scores[key];
      if (raw === undefined || raw === '') continue;
      if (!/^\d{1,3}$/.test(raw) || Number(raw) > 100) {
        throw new Error(`Η βαθμολογία για «${label}» πρέπει να είναι ακέραιος από 0 έως 100.`);
      }
      result[group.key][key] = Number(raw);
    }
  }
  for (const [key,label] of evaluationOverallFields) {
    const value = narrative[key]?.trim();
    if (!value) continue;
    if (value.length > 1000) throw new Error(`Το πεδίο «${label}» δέχεται έως 1.000 χαρακτήρες.`);
    result.overall[key] = value;
  }
  return result;
}

export function recordedEvaluationFields(evaluation: EvaluationReadout) {
  const scores = evaluationScoreGroups.map(group => ({
    label: group.label,
    fields: group.fields.flatMap(([key,label]) => {
      const value = evaluation[group.key][key];
      return typeof value === 'number' && Number.isInteger(value) && value >= 0 && value <= 100
        ? [{key,label,value}] : [];
    })
  })).filter(group => group.fields.length > 0);
  const narratives = evaluationOverallFields.flatMap(([key,label]) => {
    const value = evaluation.overall[key];
    return typeof value === 'string' && value.length <= 1000 && value.trim() ? [{key,label,value}] : [];
  });
  return {scores,narratives};
}
