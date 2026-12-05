/** Pending edits must not be silently lost, but no client guard may retain
 * private data after an identity/scope change. */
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
