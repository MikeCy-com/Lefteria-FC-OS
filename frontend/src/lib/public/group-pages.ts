import type {PublicGroup} from './types';
import {academyGroupLink} from './navigation.ts';
export const GROUP_PAGES=[['roster','ΡΟΣΤΕΡ'],['training','ΠΡΟΠΟΝΗΣΕΙΣ'],['matches','ΑΓΩΝΕΣ'],['results','ΑΠΟΤΕΛΕΣΜΑΤΑ'],['statistics','ΣΤΑΤΙΣΤΙΚΑ'],['gallery','ΓΚΑΛΕΡΙ']] as const;
export type GroupPage=typeof GROUP_PAGES[number][0];
export function isGroupPage(value:unknown):value is GroupPage{return GROUP_PAGES.some(([key])=>key===value)}
export function groupPagePath(group:Pick<PublicGroup,'id'|'name'>,section:GroupPage):string{
 return academyGroupLink(group)+(section==='roster'?'':'/'+section);
}
export function legacyGroupSection(hash:string):GroupPage|null{
 const value=hash.startsWith('#')?hash.slice(1):'';
 return isGroupPage(value)?value:null;
}
