export type FanCommunityProfile = {
  handle: string | null;
  display_name: string;
  bio: string;
  city: string;
  revision: number;
  has_cover: boolean;
  can_use_cover: boolean;
};
export type FanProfileChanges = Pick<FanCommunityProfile,'display_name'|'bio'|'city'> & {handle:string;expected_version:number};
export function readFanCommunityProfile(value: unknown): FanCommunityProfile {
  if (!value || typeof value !== 'object') throw new Error('Μη έγκυρο προφίλ.');
  const p=value as Record<string,unknown>;
  if (!(p.handle===null || typeof p.handle==='string' && /^[a-z0-9][a-z0-9_.-]{1,28}[a-z0-9]$/.test(p.handle)) ||
      typeof p.display_name!=='string' || p.display_name.length<1 || p.display_name.length>60 ||
      typeof p.bio!=='string' || p.bio.length>240 || typeof p.city!=='string' || p.city.length>80 ||
      typeof p.revision!=='number' || !Number.isSafeInteger(p.revision) || p.revision<0 ||
      typeof p.has_cover!=='boolean' || typeof p.can_use_cover!=='boolean') throw new Error('Μη έγκυρο προφίλ.');
  return {handle:p.handle,display_name:p.display_name,bio:p.bio,city:p.city,
    revision:p.revision,has_cover:p.has_cover,can_use_cover:p.can_use_cover};
}
