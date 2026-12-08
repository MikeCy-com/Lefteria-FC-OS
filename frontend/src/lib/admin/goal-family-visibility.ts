const academy = 'lefteria_fc_academy';
const uuid = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;
const object = (value:unknown):value is Record<string,unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value);

export function readFamilyVisibility(data:unknown, player:string, goal:string, version:number) {
  if (!object(data) || data.organization_id !== academy || data.player_id !== player ||
      !Array.isArray(data.shares) || data.shares.length > 100) throw new Error('invalid sharing list');
  const seen = new Set<string>();
  let result = {shared:false, sharingVersion:0, stale:false};
  for (const row of data.shares) {
    if (!object(row) || typeof row.goal_id !== 'string' || !uuid.test(row.goal_id) || seen.has(row.goal_id) ||
        typeof row.goal_version !== 'number' || !Number.isSafeInteger(row.goal_version) || row.goal_version < 1 ||
        typeof row.sharing_version !== 'number' || !Number.isSafeInteger(row.sharing_version) || row.sharing_version < 1 ||
        typeof row.shared !== 'boolean') throw new Error('invalid sharing record');
    seen.add(row.goal_id);
    if (row.goal_id === goal) result = {shared:row.shared, sharingVersion:row.sharing_version, stale:row.goal_version !== version};
  }
  return result;
}

export function confirmedFamilyVisibility(receipt:unknown, player:string, goal:string, version:number, previous:number, shared:boolean) {
  return object(receipt) && receipt.organization_id === academy && receipt.player_id === player && receipt.goal_id === goal &&
    receipt.goal_version === version && receipt.sharing_version === previous+1 && receipt.shared === shared;
}
