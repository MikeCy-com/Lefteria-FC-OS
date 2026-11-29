export function isPublicHttps(value: unknown): boolean;
export type FooterSocialLink = { platform: string; url: string; testId: string };
export type FooterSocialGroup = { id: string; label: string; links: FooterSocialLink[] };
export function footerSocialGroups(site: {
  first_team_socials?: readonly { platform?: string; url?: string }[] | null;
  academy_socials?: readonly { platform?: string; url?: string }[] | null;
  legacy_socials?: readonly { platform?: string; url?: string }[] | null;
  club?: { social_links?: Record<string, string | null | undefined> | null } | null;
} | null): FooterSocialGroup[];
