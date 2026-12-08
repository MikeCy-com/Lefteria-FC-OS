import type { PublicReview } from './types';

// Original ReviewsStrip at Lefteria FC 380b4022f0ab0db95fbc52a8613711160a5037a5
// reads approved reviews with no scope and hides the section when none exist.
// The public sections projection already drops pending rows and email addresses.
// A review stored for both organizations is one review, not two.

const roleLabels = new Map<string, string>([
  ['parent', 'Γονέας'],
  ['player', 'Παίκτης'],
  ['supporter', 'Οπαδός'],
  ['Γονέας', 'Γονέας'],
  ['Παίκτης', 'Παίκτης'],
  ['Αθλητής', 'Αθλητής'],
  ['Οπαδός', 'Οπαδός'],
  ['Φίλαθλος', 'Φίλαθλος']
]);

export function reviewRoleLabel(role: string | null | undefined): string | null {
  if (!role) return null;
  return roleLabels.get(role.trim()) ?? null;
}

function sameReview(left: PublicReview, right: PublicReview): boolean {
  return left.author_name === right.author_name
    && left.author_role === right.author_role
    && Number(left.rating) === Number(right.rating)
    && left.title === right.title
    && left.body === right.body
    && left.response === right.response
    && left.published_at === right.published_at;
}

function publishedReview(row: PublicReview, organization: 'lefteria_fc' | 'lefteria_fc_academy'): PublicReview | null {
  if (row?.organization_id !== organization) return null;
  if (typeof row.id !== 'string' || row.id.length === 0 || row.id.length > 128) return null;
  if (typeof row.author_name !== 'string' || row.author_name.trim() === '') return null;
  if (typeof row.body !== 'string' || row.body.trim() === '') return null;
  if (typeof row.rating !== 'number' &&
      !(typeof row.rating === 'string' && row.rating.trim() !== '')) return null;
  const rating = Number(row.rating);
  if (!Number.isInteger(rating) || rating < 1 || rating > 5) return null;
  return {
    id: row.id,
    organization_id: organization,
    author_name: row.author_name,
    author_role: typeof row.author_role === 'string' ? row.author_role : null,
    rating,
    title: typeof row.title === 'string' && row.title.trim() !== '' ? row.title : null,
    body: row.body,
    response: typeof row.response === 'string' && row.response.trim() !== '' ? row.response : null,
    published_at: typeof row.published_at === 'string' ? row.published_at : null
  };
}

export function publishedHomeReviews(
  club: readonly PublicReview[] | null | undefined,
  academy: readonly PublicReview[] | null | undefined
): PublicReview[] {
  const byId = new Map<string, PublicReview>();
  const rejected = new Set<string>();
  const sources = [
    [club, 'lefteria_fc'],
    [academy, 'lefteria_fc_academy']
  ] as const;
  for (const [rows, organization] of sources) {
    for (const row of rows ?? []) {
      const next = publishedReview(row, organization);
      if (!next) continue;
      const existing = byId.get(next.id);
      if (!existing) {
        byId.set(next.id, next);
        continue;
      }
      if (!sameReview(existing, next)) rejected.add(next.id);
    }
  }
  for (const id of rejected) byId.delete(id);
  return [...byId.values()].sort((left, right) =>
    (right.published_at ?? '').localeCompare(left.published_at ?? '') || left.id.localeCompare(right.id));
}

export function reviewSummary(reviews: readonly PublicReview[]): { count: number; average: number; stars: number } | null {
  if (reviews.length === 0) return null;
  const total = reviews.reduce((sum, row) => sum + Number(row.rating), 0);
  const average = Math.round((total / reviews.length) * 100) / 100;
  return { count: reviews.length, average, stars: Math.round(average) };
}
