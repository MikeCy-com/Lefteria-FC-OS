import type {WebAdminSession} from './controller.ts';

type Task = {id:string;href:string};
const slot='club.workboard.first.v1';

// The input stays in memory. Only the opaque scope and one allowed task ID
// may survive a page reload in this tab.
export function priorityContext(user:WebAdminSession['user'],expiresAt:string,tasks:readonly Task[]) {
  if(!user.id||!expiresAt||!tasks.length)return '';
  return JSON.stringify([user.id,expiresAt,user.role,user.organizations.map(o=>o.id).sort(),
    [...user.permissions].sort(),tasks.map(t=>[t.id,t.href])]);
}

export async function priorityScope(context:string) {
  if(!context)return '';
  try {
    const digest=await crypto.subtle.digest('SHA-256',new TextEncoder().encode(context));
    return Array.from(new Uint8Array(digest),byte=>byte.toString(16).padStart(2,'0')).join('');
  } catch {return '';}
}

export function firstTask<T extends Task>(tasks:readonly T[],id:string):readonly T[] {
  const index=tasks.findIndex(t=>t.id===id);
  return index<=0?tasks:[tasks[index],...tasks.slice(0,index),...tasks.slice(index+1)];
}

export function restorePriority(scope:string,tasks:readonly Task[]) {
  try {
    const stored=sessionStorage.getItem(slot);
    if(!stored)return '';
    const match=scope&&tasks.find(t=>stored===scope+':'+t.id);
    if(match)return match.id;
    sessionStorage.removeItem(slot);
  } catch { /* Storage can be disabled. Keep using the live board. */ }
  return '';
}

export function savePriority(scope:string,tasks:readonly Task[],id:string) {
  const selected=tasks.some(t=>t.id===id)?id:'';
  try {
    if(scope&&selected)sessionStorage.setItem(slot,scope+':'+selected);
    else sessionStorage.removeItem(slot);
  } catch { /* A selection is still useful until the page closes. */ }
  return selected;
}
