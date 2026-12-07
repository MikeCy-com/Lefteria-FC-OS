export function childProfileHref(childId: string, progress = false) {
  const query = new URLSearchParams({ tab:'children', player_id:childId });
  if (progress) query.set('view','progress');
  return '/app?' + query.toString();
}

export function followChildLink(event: MouseEvent & {currentTarget: HTMLAnchorElement},
  navigate?: (href: string) => void | Promise<void>, busy = false) {
  if (busy) { event.preventDefault(); return; }
  if (!navigate || event.defaultPrevented || event.button !== 0 ||
    event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
  event.preventDefault();
  void navigate(event.currentTarget.pathname + event.currentTarget.search);
}

export type GuardianCoachReport = { id:string; text:string; published_at:string };
export type GuardianChildProgress = { player_id:string; organization_id:string; training_hub_eligible:boolean; coach_reports:GuardianCoachReport[] };

export function verifiedGuardianChildProgress(value: unknown, playerId: string, owner: string): value is GuardianChildProgress {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
  const row = value as Record<string,unknown>;
  if (Object.keys(row).sort().join(',') !== 'coach_reports,organization_id,player_id,training_hub_eligible' ||
    row.player_id !== playerId || row.organization_id !== owner ||
    !['lefteria_fc','lefteria_fc_academy'].includes(owner) || typeof row.training_hub_eligible !== 'boolean' ||
    (row.training_hub_eligible && owner !== 'lefteria_fc_academy') ||
    !Array.isArray(row.coach_reports) || row.coach_reports.length > 20) return false;
  const seen = new Set<string>();
  return row.coach_reports.every(report => {
    if (!report || typeof report !== 'object' || Object.keys(report).sort().join(',') !== 'id,published_at,text' ||
      typeof report.id !== 'string' || !/^[a-f\d]{8}-(?:[a-f\d]{4}-){3}[a-f\d]{12}$/i.test(report.id) || seen.has(report.id) ||
      typeof report.text !== 'string' || !report.text.trim() || typeof report.published_at !== 'string' ||
      !/^\d{4}-\d{2}-\d{2}T/.test(report.published_at) || !Number.isFinite(Date.parse(report.published_at))) return false;
    seen.add(report.id);
    return true;
  });
}
