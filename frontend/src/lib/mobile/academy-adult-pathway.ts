export const ACADEMY_ADULT_PATHWAY = '/api/mobile/hub/training-adult-pathway' as const;

export type AcademyAdultLesson = {
  locale: 'el';
  revision: number;
  digest: string;
  title: string;
  body: string;
  accessible_text: string;
};

// The parent must bind both functions to the same current authenticated
// Academy Player session and fresh server-authorized route. No client DOB
// or role alone is permission. The API independently enforces eligibility.
export type AcademyAdultPathwayAccess = Readonly<{
  isCurrent: () => boolean;
  // Call invalidate on relevant session/role/route changes, even when the
  // parent retains the same capability object. Return the unsubscribe.
  subscribe: (invalidate: () => void) => () => void;
  request: (path: typeof ACADEMY_ADULT_PATHWAY, init: RequestInit) => Promise<Response>;
}>;

const keys = ['locale', 'revision', 'digest', 'title', 'body', 'accessible_text'] as const;
const domain = 'academy-adult-editorial:lefteria_fc_academy:el:v1';
const forbidden = /[<>]|[a-z][a-z0-9+.-]*:\/\/|www\.|(?:javascript|data|vbscript|file|blob|mailto|tel|sms):|\]\(|\]\[/iu;

function text(value: unknown, limit: number, multiline: boolean): value is string {
  if (typeof value !== 'string' || value.length > limit * 2 || value.trim().length === 0 ||
    value.normalize('NFC') !== value || forbidden.test(value) ||
    /\p{Cc}/u.test(multiline ? value.replaceAll('\n', '') : value)) return false;
  let length = 0;
  for (const scalar of value) {
    const code = scalar.codePointAt(0)!;
    if (++length > limit || (code >= 0xd800 && code <= 0xdfff)) return false;
  }
  return true;
}

export function parseAcademyAdultLesson(value: unknown): AcademyAdultLesson | null {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) return null;
  const item = value as Record<string, unknown>;
  if (Object.keys(item).length !== keys.length || !keys.every(key => Object.hasOwn(item, key))) return null;
  const { locale, revision, digest, title, body, accessible_text } = item;
  if (locale !== 'el' || typeof revision !== 'number' || !Number.isInteger(revision) ||
    revision < 1 || revision > 2147483647 || typeof digest !== 'string' ||
    digest.length !== 64 || !/^[0-9a-f]{64}$/u.test(digest) ||
    !text(title, 160, false) || !text(body, 10000, true) || !text(accessible_text, 4000, true)) return null;
  return { locale, revision, digest, title, body, accessible_text };
}

async function verifiedDigest(lesson: AcademyAdultLesson): Promise<boolean> {
  const codec = new TextEncoder();
  const tag = codec.encode(domain);
  const fields = [lesson.title, lesson.body, lesson.accessible_text].map(value => codec.encode(value));
  const packet = new Uint8Array(tag.length + fields.reduce((size, value) => size + 4 + value.length, 0));
  const lengths = new DataView(packet.buffer);
  packet.set(tag);
  let offset = tag.length;
  for (const field of fields) {
    lengths.setUint32(offset, field.length, false);
    packet.set(field, offset + 4);
    offset += 4 + field.length;
  }
  const bytes = new Uint8Array(await crypto.subtle.digest('SHA-256', packet));
  return Array.from(bytes, byte => byte.toString(16).padStart(2, '0')).join('') === lesson.digest;
}

const stopped = Symbol('adult-pathway stream stopped');

function cancelBody(body: ReadableStream<Uint8Array> | ReadableStreamDefaultReader<Uint8Array>): void {
  // A custom transport may ignore the signal or never settle cancel().
  // Cancellation is best effort, and must not hold or reject the UI task.
  try { void body.cancel().catch(() => {}); } catch { /* already closed */ }
}

async function nextChunk(reader: ReadableStreamDefaultReader<Uint8Array>, current: () => boolean,
  signal: AbortSignal): Promise<ReadableStreamReadResult<Uint8Array> | typeof stopped> {
  if (!current()) return stopped;
  let abort!: () => void;
  const interruption = new Promise<typeof stopped>(resolve => { abort = () => resolve(stopped); });
  signal.addEventListener('abort', abort, { once: true });
  try {
    if (!current()) return stopped;
    // Promise.race observes any later read rejection, even if abort wins.
    const part = await Promise.race([reader.read(), interruption]);
    return current() ? part : stopped;
  } finally { signal.removeEventListener('abort', abort); }
}

async function boundedJSON(response: Response, current: () => boolean, signal: AbortSignal): Promise<unknown> {
  const maxBytes = 180_000;
  if (!response.body) return null;
  let length = 0, finished = false;
  let raw = '';
  const decoder = new TextDecoder('utf-8', { fatal: true });
  const reader = response.body.getReader();
  try {
    for (;;) {
      if (!current()) return null;
      const part = await nextChunk(reader, current, signal);
      if (part === stopped || !current()) return null;
      if (part.done) { finished = true; break; }
      length += part.value.byteLength;
      if (length > maxBytes) return null;
      raw += decoder.decode(part.value, { stream: true });
    }
    return current() ? JSON.parse(raw + decoder.decode()) as unknown : null;
  } finally {
    raw = '';
    if (!finished) cancelBody(reader);
    reader.releaseLock();
  }
}

export async function readAcademyAdultLesson(access: AcademyAdultPathwayAccess, signal: AbortSignal,
  liveView: () => boolean): Promise<AcademyAdultLesson | null> {
  const current = () => !signal.aborted && liveView() && access.isCurrent();
  if (!current()) return null;
  const response = await access.request(ACADEMY_ADULT_PATHWAY, {
    method: 'GET', cache: 'no-store', credentials: 'same-origin', redirect: 'error',
    headers: { Accept: 'application/json' }, signal,
  });
  const control = (response.headers.get('Cache-Control') ?? '').toLowerCase().split(',').map(d => d.trim());
  const type = (response.headers.get('Content-Type') ?? '').split(';', 1)[0].trim().toLowerCase();
  if (!current() || response.status !== 200 || response.redirected ||
    !control.includes('private') || !control.includes('no-store') || control.includes('public') ||
    type !== 'application/json') {
    if (response.body) cancelBody(response.body);
    return null;
  }
  const lesson = parseAcademyAdultLesson(await boundedJSON(response, current, signal));
  if (!lesson || !current() || !(await verifiedDigest(lesson))) return null;
  return current() ? lesson : null;
}
