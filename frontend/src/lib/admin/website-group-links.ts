import { createApiClient } from '../api/client.ts';
import type { PublicOrganization } from '../public/types';

// The anonymous match feed alone cannot grant a staff shortcut. Consult the
// existing authenticated directory and retain only ids visible to this actor.
export async function visibleGroupIds(owner:PublicOrganization, signal:AbortSignal) {
  const api=createApiClient({baseUrl:location.origin});
  const {response,data}=await api.GET('/api/admin/football/audiences',{
    params:{query:{organization_id:owner}},mode:'same-origin',credentials:'same-origin',
    cache:'no-store',redirect:'error',signal
  });
  if (response.status!==200 || response.redirected || data?.ready!==true || data.organization_id!==owner ||
      !Array.isArray(data.groups) || data.groups.length>150) return null;
  const ids=new Set<string>();
  const kind=owner==='lefteria_fc'?'team':'academy_group';
  for(const group of data.groups){
    if (group?.kind!==kind || typeof group.id!=='string' || !group.id.trim() || group.id.length>128 ||
        ids.has(group.id))return null;
    ids.add(group.id);
  }
  return ids;
}
