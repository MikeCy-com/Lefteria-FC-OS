/** Pending edits must not be silently lost, but no client guard may retain
 * private data after an identity/scope change. */
// The page uses this hook only for in-place navigation (no router event).
export const PLAYER360_WORKSPACE_GUARDS=Symbol('player360-workspace-guards');
export type Player360WorkspaceGuards=Set<()=>boolean>;

export type ProfileEditState='clean'|'dirty'|'saving';
export function profileEditState(allowed:boolean,dirty:boolean,busy:boolean):ProfileEditState{
 return !allowed?'clean':busy?'saving':dirty?'dirty':'clean';
}
export function mayLeaveProfile(state:ProfileEditState,confirmDiscard:()=>boolean):boolean{
 return state==='clean'||(state==='dirty'&&confirmDiscard());
}

export type ProfileRequestScope={player:string;actor:string;section:string};
export function profileRequestCurrent(expected:ProfileRequestScope,current:ProfileRequestScope,disposed:boolean,aborted=false):boolean{
 return !disposed&&!aborted&&expected.player===current.player&&expected.actor===current.actor&&expected.section===current.section;
}
export function confirmedProfileWrite(value:unknown,player:string,expectedRevision:number):boolean{
 if(!value||typeof value!=='object'||Array.isArray(value))return false;
 const row=value as Record<string,unknown>;
 return row.organization_id==='lefteria_fc_academy'&&row.player_id===player&&row.updated===true&&
   Number.isSafeInteger(expectedRevision)&&expectedRevision>=0&&row.revision===expectedRevision+1;
}

/** Return only to the same verified roster workspace. Never take a raw
 * return URL from the player or registration query. */
export function player360ReturnHref(owner:'lefteria_fc'|'lefteria_fc_academy',group:string|null):string{
 const query=new URLSearchParams({organization_id:owner});
 if(group){query.set('group_id',group);query.set('tab','players');}
 else query.set('view','players');
 return '/admin/groups?'+query.toString();
}

/** Navigation context and record membership must agree. Neither grants access. */
export function verifiedPlayer360ReturnGroup(owner:'lefteria_fc'|'lefteria_fc_academy',candidate:string|null,
 visibleGroups:readonly string[],memberGroups:readonly string[]):string|null{
 return owner==='lefteria_fc_academy'&&candidate&&visibleGroups.includes(candidate)&&memberGroups.includes(candidate)
   ?candidate:null;
}
