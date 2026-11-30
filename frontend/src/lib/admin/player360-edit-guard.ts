/** Pending edits must not be silently lost, but no client guard may retain
 * private data after an identity/scope change. */
export type ProfileEditState='clean'|'dirty'|'saving';
export function profileEditState(allowed:boolean,dirty:boolean,busy:boolean):ProfileEditState{
 return !allowed?'clean':busy?'saving':dirty?'dirty':'clean';
}
export function mayLeaveProfile(state:ProfileEditState,confirmDiscard:()=>boolean):boolean{
 return state==='clean'||(state==='dirty'&&confirmDiscard());
}
