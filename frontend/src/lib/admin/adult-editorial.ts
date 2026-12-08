const MAX_VERSION = 2147483647;
const digest = /^[0-9a-f]{64}$/u;

export type LessonText = { title: string; body: string; accessible_text: string };
export type Lesson =
  | { status: 'empty'; revision: 0; digest: null; title: null; body: null; accessible_text: null }
  | ({ status: 'draft' | 'approved'; revision: number; digest: string } & LessonText);

export type Publication =
  | { status: 'unpublished'; sequence: 0; revision: null; digest: null }
  | { status: 'published' | 'withdrawn'; sequence: number; revision: number; digest: string };

export const EDITORIAL = '/api/admin/hub/training-adult-editorial';
export const PUBLICATION = '/api/admin/hub/training-adult-publication';

function exact(value: unknown, keys: string[]): Record<string, unknown> | null {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) return null;
  const item = value as Record<string, unknown>;
  return Object.keys(item).length === keys.length && keys.every(key => Object.hasOwn(item, key)) ? item : null;
}
function version(value: unknown): value is number {
  return typeof value === 'number' && Number.isInteger(value) && value >= 0 && value <= MAX_VERSION;
}
function digestValue(value: unknown): value is string {
  return typeof value === 'string' && value.length === 64 && digest.test(value);
}
function bounded(value: unknown, limit: number): value is string {
  return typeof value === 'string' && value.trim().length > 0 && Array.from(value).length <= limit &&
    !/\p{Cc}/u.test(value.replaceAll('\n', ''));
}
export function hasLessonText(value: LessonText): boolean {
  return bounded(value.title, 160) && !value.title.includes('\n') &&
    bounded(value.body.replaceAll('\r\n', '\n'), 10000) &&
    bounded(value.accessible_text.replaceAll('\r\n', '\n'), 4000);
}
export function parseLesson(value: unknown): Lesson | null {
  const item = exact(value, ['status', 'revision', 'digest', 'title', 'body', 'accessible_text']);
  if (!item || !version(item.revision)) return null;
  const { status, revision, digest, title, body, accessible_text } = item;
  if (status === 'empty' && revision === 0 && digest === null && title === null && body === null && accessible_text === null)
    return { status, revision, digest, title, body, accessible_text };
  if ((status === 'approved' || status === 'draft') && revision > 0 && digestValue(digest) &&
      bounded(title, 160) && !title.includes('\n') && bounded(body, 10000) && bounded(accessible_text, 4000))
    return { status, revision, digest, title, body, accessible_text };
  return null;
}
export function parsePublication(value: unknown): Publication | null {
  const item = exact(value, ['status', 'sequence', 'revision', 'digest']);
  if (!item || !version(item.sequence)) return null;
  const { status, sequence, revision, digest } = item;
  if (status === 'unpublished' && sequence === 0 && revision === null && digest === null)
    return { status, sequence, revision, digest };
  if ((status === 'published' || status === 'withdrawn') && sequence > 0 && version(revision) &&
      revision > 0 && digestValue(digest)) return { status, sequence, revision, digest };
  return null;
}
