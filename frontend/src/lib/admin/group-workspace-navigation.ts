/** Canonical scoped group section link; no stale player, location or creation
 * parameters carry across group sections. This is presentation, not auth. */
export function groupWorkspaceHref(
  organization:'lefteria_fc'|'lefteria_fc_academy',groupId:string,tab:string
):string {
  return '/admin/groups?'+new URLSearchParams({organization_id:organization,group_id:groupId,tab}).toString();
}
