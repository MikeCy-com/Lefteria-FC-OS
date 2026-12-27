// The existing club endpoint is restricted to the legacy OS workflow.
// The dedicated panel always requests the separately authorized FootVers API.
export function moderationRoute(path:string, footVers:boolean) {
  if (!footVers) return path;
  const route=path.replace(/^\/api\/admin\/social\/fan-content(?=\/)/,'/api/admin/footvers/moderation')
    .replace(/^\/api\/admin\/social\/fan-profiles(?=[/?]|$)/,'/api/admin/footvers/moderation/profiles');
  if (!route.startsWith('/api/admin/footvers/moderation/')) throw Error('Invalid FootVers path');
  return route+(route.includes('?')?'&':'?')+'organization_id=lefteria_fc';
}
