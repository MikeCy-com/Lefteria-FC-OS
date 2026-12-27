import type { components } from '../api/schema';
import type { FixturePage } from './fixture-history';
import type { PublicPageData } from './types';
import type { AcademySportingProfile } from './academy-sporting-profile';

export type PublicSections = components['schemas']['PublicSectionsResult'];
export type SectionPlayer = components['schemas']['PublicSectionPlayer'];
export type SectionStaff = components['schemas']['PublicSectionStaff'];
export type SectionStatistics = components['schemas']['PublicSectionStatistics'];
export type TeamTab = 'overview' | 'roster' | 'staff' | 'schedule' | 'results' | 'gallery' | 'venues' | 'statistics' | 'standings';
export type PublicSectionPageData = PublicPageData & { sections: PublicSections | null; sectionsAvailable: boolean };
export type TeamPageData = PublicSectionPageData & { tab: TeamTab; fixtureHistoryComplete?: boolean; fixturePage?: FixturePage; selectedTeamId: string | null };
export type PlayerRosterContext = {
  groupId:string|null; name:string; banner:string|null;
  neighbours:{direction:'previous'|'next';name:string;image:string|null;href:string}[];
};
export type PlayerPageData = PublicPageData & { rosterContext?:PlayerRosterContext; player: SectionPlayer; sportingProfile: AcademySportingProfile | null; gallery: PublicSections['gallery']; season: string | null; returnTeamId: string | null; returnTeamSlug: string | null };
export type StaffPageData = PublicPageData & { staff: SectionStaff; returnTeamId: string | null; returnTeamSlug: string | null };
