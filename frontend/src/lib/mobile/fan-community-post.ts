export type FanPost = {
  id: string;
  body: string;
  tags: string[];
  revision: number;
  created_at: string;
  changed_at: string;
  audience: 'private';
  images: number[];
};
export type FanPostPage = {items: FanPost[]; next_offset: number|null};
export const fanPostId = (id: string) => /^[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/i.test(id);
function integer(value: unknown,min:number,max:number): value is number {
  return typeof value==='number' && Number.isSafeInteger(value) && value>=min && value<=max;
}
export function readFanPost(value: unknown): FanPost {
  if (!value || typeof value!=='object') throw new Error('Μη έγκυρη ανάρτηση.');
  const p=value as Record<string,unknown>;
  if (typeof p.id!=='string' || !fanPostId(p.id) || typeof p.body!=='string' || [...p.body].length>2000 ||
      !Array.isArray(p.tags) || p.tags.length>20 || !p.tags.every(t=>typeof t==='string' && /^[\p{L}\p{N}\p{M}_]{1,64}$/u.test(t)) ||
      !integer(p.revision,1,2147483647) || p.audience!=='private' || !Array.isArray(p.images) ||
      p.images.length>4 || new Set(p.images).size!==p.images.length || !p.images.every(i=>integer(i,1,4)) ||
      typeof p.created_at!=='string' || !Number.isFinite(Date.parse(p.created_at)) ||
      typeof p.changed_at!=='string' || !Number.isFinite(Date.parse(p.changed_at))) throw new Error('Μη έγκυρη ανάρτηση.');
  return {id:p.id,body:p.body,tags:p.tags,revision:p.revision,audience:p.audience,
    created_at:p.created_at,changed_at:p.changed_at,images:p.images};
}
export function readFanPostPage(value: unknown): FanPostPage {
  if (!value || typeof value!=='object' || !('items' in value) || !Array.isArray(value.items) || value.items.length>20 ||
      !('next_offset' in value) || !(value.next_offset===null || integer(value.next_offset,1,10000))) throw new Error('Μη έγκυρη ροή.');
  return {items:value.items.map(readFanPost),next_offset:value.next_offset};
}
