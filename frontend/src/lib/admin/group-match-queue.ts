export type MatchQueueRow={opponent_id:string;playing_field_id:string;match_date:string;kickoff_local:string;competition:string;home_game:boolean;arrival_local?:string;match_type?:string;google_maps_url?:string;season_id?:string};
const uuid=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
export function validMatchQueueRow(row:MatchQueueRow):boolean{
  return (row.season_id === undefined || (typeof row.season_id === 'string' && row.season_id.trim().length > 0 && row.season_id.length <= 128)) &&
    uuid.test(row.opponent_id)&&uuid.test(row.playing_field_id)&&
    /^\d{4}-\d{2}-\d{2}$/.test(row.match_date)&&Number.isFinite(Date.parse(row.match_date))&&
    new Date(row.match_date).toISOString().slice(0,10)===row.match_date&&
    /^([01]\d|2[0-3]):[0-5]\d$/.test(row.kickoff_local)&&
    (!row.arrival_local||(/^([01]\d|2[0-3]):[0-5]\d$/.test(row.arrival_local)&&row.arrival_local<=row.kickoff_local))&&
    (!row.match_type||['friendly','official','tournament','other'].includes(row.match_type))&&
    (!row.google_maps_url||(row.google_maps_url.length<=2048&&/^https:\/\/(?:(?:www\.)?google\.[a-z.]+\/maps(?:\/|\?|$)|maps\.app\.goo\.gl\/)[^\s]*$/i.test(row.google_maps_url)))&&
    row.competition.length<=160&&!/[\x00-\x1f\x7f]/.test(row.competition)&&typeof row.home_game==='boolean';
}
export function matchQueueConflict(row:Pick<MatchQueueRow,'match_date'|'kickoff_local'>,
  existing:readonly Pick<MatchQueueRow,'match_date'|'kickoff_local'>[]):boolean{
  return existing.some(d=>d.match_date===row.match_date&&d.kickoff_local.slice(0,5)===row.kickoff_local.slice(0,5));
}
