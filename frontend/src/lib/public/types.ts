import type { components } from '../api/schema';

export type PublicOrganization = 'lefteria_fc' | 'lefteria_fc_academy';
export type PublicNewsScope = PublicOrganization | null;
export type PublicClub = components['schemas']['PublicClub'];
export type PublicTeam = components['schemas']['PublicTeam'];
export type PublicGroup = components['schemas']['PublicAcademyGroup'];
export type PublicArticle = components['schemas']['PublicArticle'];
export type PublicFixture = components['schemas']['PublicFixture'];
export type PublicSectionFixture = components['schemas']['PublicSectionFixtureView'];
export type PublicSectionStanding = components['schemas']['PublicSectionStanding'];
export type PublicSite = components['schemas']['PublicSiteResult'];
export type PublicNews = components['schemas']['PublicNewsResult'];
export type PublicPageData = { mastheadCrest?: string | null; site: PublicSite | null; branding: PublicClub | null; available: boolean; organization: PublicOrganization; navigationGroups: PublicGroup[] };
export type PublicHomePotm = {
  status: 'published' | 'not-published' | 'unavailable';
  monthKey: string | null;
  snapshotAt: string | null;
  totalVotes: number | null;
  candidates: { id: string; name: string; number: number; position: string | null; imageUrl: string | null; votes: number | null }[];
  votingOpen?:boolean;
  source?: 'native-closed';
};
/** Published sponsor mark. The homepage must not carry the rest of a sections payload. */
export type HomeSponsorCard = {
  public_slug?: string;
  public_slug_aliases?: string[];
  transitional_slug?: string;
  id: string;
  organization_id: PublicOrganization;
  name: string;
  logo_url: string | null;
  display_order: number;
};
export type PublicReview = components['schemas']['PublicSectionReview'];
export type HomeBirthday = { name:string; month:number; day:number; today:boolean };
export type PublicHomeData = PublicPageData & {
  news: PublicNews | null;
  newsAvailable: boolean;
  homeSponsors: HomeSponsorCard[];
  reviews: PublicReview[];
  homeStandings: PublicSectionStanding[];
  homeProductImage: string | null;
  featuredProduct?: {name:string;image:string}|null;
  homePotm: PublicHomePotm;
  birthdays: HomeBirthday[];
  birthdaysAvailable: boolean;
  homeFootballAvailable: boolean;
  homeAcademyAvailable?: boolean;
  homeCmsAvailable?: boolean;
  academyCmsAvailable?: boolean;
  homeReadId?: string;
  reviewStats?: { count:number; average:number; stars:number } | null;
  report?:{fixture:string;href:string}|null;
};
