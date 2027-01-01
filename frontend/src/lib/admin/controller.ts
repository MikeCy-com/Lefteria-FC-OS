import { writable } from 'svelte/store';
import { createApiClient } from '../api/client.ts';
import type { components } from '../api/schema';
import { isAdminRole } from './permissions.ts';

export type WebAdminSession = components['schemas']['WebAdminSessionDto'];
export type AdminRememberDays = null | 30 | 60 | 90;
export interface AdminAuthState {
  status: 'initializing' | 'anonymous' | 'sms' | 'authenticated' | 'unavailable';
  session: WebAdminSession | null;
  busy: boolean;
  error: string | null;
  /** Local, non-secret authority generation; never a cookie or API credential. */
  sessionGeneration: number;
}

const UNAVAILABLE = 'Η υπηρεσία διαχείρισης δεν είναι διαθέσιμη. Δοκιμάστε ξανά.';
const SMS_UNAVAILABLE = 'Η επαλήθευση με SMS δεν είναι διαθέσιμη αυτή τη στιγμή. ' +
  'Αν ζητήσατε πρόσφατα κωδικό, δοκιμάστε ξανά ένα λεπτό μετά το τελευταίο αίτημα. ' +
  'Αν το πρόβλημα επιμένει, επικοινωνήστε με τον σύλλογο.';
const EXPIRED = 'Η σύνδεσή σας έληξε. Συνδεθείτε ξανά.';
const TWO_FACTOR = 'Ο λογαριασμός απαιτεί δεύτερο παράγοντα. Η σύνδεση 2FA δεν είναι ακόμη διαθέσιμη.';
const mutation = { credentials: 'same-origin' as const, headers: { 'X-Lefteria-Admin': '1', 'Content-Type': 'application/json' } };

class AdminApiFailure extends Error {
  readonly status: number;
  readonly code: string | null;
  constructor(status: number, code: string | null) { super('Admin request failed.'); this.status = status; this.code = code; }
}

function sessionData(result: { data?: WebAdminSession | components['schemas']['AdminSmsPendingLogin']; error?: unknown; response: Response }): WebAdminSession {
  if (!result.response.ok || result.data === undefined) {
    const error = result.error;
    const code = error && typeof error === 'object' && 'code' in error && typeof error.code === 'string' ? error.code : null;
    throw new AdminApiFailure(result.response.status, code);
  }
  const session = result.data;
  if (!session || !('user' in session) || !session.user || !isAdminRole(session.user.role) || typeof session.user.id !== 'string' ||
      typeof session.user.username !== 'string' || typeof session.user.name !== 'string' ||
      !Array.isArray(session.user.permissions) || !session.user.permissions.every(p => typeof p === 'string') ||
      !Array.isArray(session.user.organizations) || !session.user.organizations.every(org =>
        (org.id === 'lefteria_fc' || org.id === 'lefteria_fc_academy') && typeof org.name === 'string') ||
      typeof session.expires_at !== 'string' || !Number.isFinite(Date.parse(session.expires_at))) {
    throw new Error('Invalid admin session response.');
  }
  return session;
}

export const ADMIN_AUTH_CONTEXT = Symbol('web-admin-auth');

export function createAdminAuthController(options: { baseUrl: string; fetch?: typeof globalThis.fetch; now?: () => number }) {
  const api = createApiClient(options);
  const now = options.now ?? Date.now;
  let state: AdminAuthState = { status: 'initializing', session: null, busy: false, error: null, sessionGeneration: 0 };
  const store = writable(state);
  let revision = 0;
  let disposed = false;
  let checking = false;
  // The pending pre-auth credential exists only in this controller closure.
  // Never publish it in store state, browser storage, URLs or telemetry.
  let pendingSms: string | null = null;

  function update(patch: Partial<AdminAuthState>) {
    if (disposed) return;
    const next = { ...state, ...patch };
    // The request revision also changes on identical /me polling. It must not
    // be used to invalidate user consent or remount an unchanged workspace.
    const previousSession = state.status === 'authenticated' ? state.session : null;
    const nextSession = next.status === 'authenticated' ? next.session : null;
    next.sessionGeneration = state.sessionGeneration + (JSON.stringify(previousSession) !== JSON.stringify(nextSession) ? 1 : 0);
    state = next;
    store.set(state);
  }

  function isSessionCurrent(generation: number | null): boolean {
    return generation !== null && !disposed && state.status === 'authenticated' && state.session !== null &&
      state.sessionGeneration === generation && Date.parse(state.session.expires_at) > now();
  }
  function captureSessionGeneration(): number | null {
    return isSessionCurrent(state.sessionGeneration) ? state.sessionGeneration : null;
  }

  function accept(session: WebAdminSession) {
    pendingSms = null;
    if (Date.parse(session.expires_at) <= now()) throw new AdminApiFailure(401, 'session_expired');
    update({ status: 'authenticated', session, error: null });
  }

  async function bootstrap() {
    if (disposed || state.busy || checking || state.status === 'sms') return false;
    const current = ++revision;
    const background = state.status === 'authenticated' && state.session !== null;
    checking = true;
    // Rechecking a current session must not unmount the workspace. A child
    // receiving 403 would otherwise remount and repeat the same denied read.
    // Initial bootstrap still blocks rendering; any failed recheck clears
    // private data, and every protected API independently authorizes access.
    if (!background) update({ status: 'initializing', session: null, busy: true, error: null });
    try {
      const result = await api.GET('/api/admin/auth/me', { credentials: 'same-origin' });
      if (current !== revision || disposed) return false;
      const session = sessionData(result);
      if (Date.parse(session.expires_at) <= now()) throw new AdminApiFailure(401, 'session_expired');
      if (!background || JSON.stringify(state.session) !== JSON.stringify(session)) accept(session);
      return true;
    } catch (error) {
      if (current !== revision || disposed) return false;
      update({ status: error instanceof AdminApiFailure && error.status === 401 ? 'anonymous' : 'unavailable', session: null,
        error: error instanceof AdminApiFailure && error.status === 401 ? null : UNAVAILABLE });
      return false;
    } finally {
      checking = false;
      if (current === revision && !background) update({ busy: false });
    }
  }

  async function smsPost(path: '/api/admin/auth/sms/verify', body: object) {
    const request = new Request(new URL(path, options.baseUrl), {
      ...mutation, method: 'POST', cache: 'no-store', body: JSON.stringify(body)
    });
    const response = await (options.fetch ?? globalThis.fetch)(request);
    const data: unknown = await response.json();
    if (!response.ok) {
      const code = data && typeof data === 'object' && 'code' in data && typeof data.code === 'string' ? data.code : null;
      throw new AdminApiFailure(response.status, code);
    }
    return { response, data };
  }

  async function login(username: string, password: string, rememberDays: AdminRememberDays) {
    if (disposed || state.busy) return false;
    const current = ++revision;
    pendingSms = null;
    update({ status: 'anonymous', session: null, busy: true, error: null });
    try {
      const result = await api.POST('/api/admin/auth/login', { ...mutation, body: { username, password, remember_days: rememberDays, sms_capable: true } });
      if (current !== revision || disposed) return false;
      if (result.response.status === 202) {
        const data = result.data;
        if (!data || typeof data !== 'object' ||
            !('challenge_token' in data) || typeof data.challenge_token !== 'string' ||
            !/^[A-Za-z0-9_-]{43}$/.test(data.challenge_token)) throw new Error('Invalid SMS challenge.');
        pendingSms = data.challenge_token;
        update({status:'sms',session:null,error:null});
        return false;
      }
      accept(sessionData(result));
      return true;
    } catch (error) {
      if (current !== revision || disposed) return false;
      pendingSms = null;
      update({ status: 'anonymous', session: null, error:
        error instanceof AdminApiFailure && error.code === 'two_factor_unavailable' ? TWO_FACTOR :
        error instanceof AdminApiFailure && error.status === 503 && error.code === 'admin_sms_unavailable' ? SMS_UNAVAILABLE :
        error instanceof AdminApiFailure && error.status === 401 ? 'Λάθος όνομα χρήστη ή κωδικός.' :
        error instanceof AdminApiFailure && error.status === 429 ? 'Πολλές προσπάθειες. Δοκιμάστε ξανά σε λίγο.' : UNAVAILABLE });
      return false;
    } finally { if (current === revision) update({ busy: false }); }
  }

  async function verifySms(code: string) {
    if (disposed || state.busy || state.status !== 'sms' || !pendingSms) return false;
    if (!/^[0-9]{6}$/.test(code)) {
      update({error:'Εισαγάγετε τον εξαψήφιο κωδικό SMS.'}); return false;
    }
    const current = ++revision;
    const challenge = pendingSms;
    update({busy:true,error:null});
    try {
      const result = await smsPost('/api/admin/auth/sms/verify',{challenge_token:challenge,code});
      if (current !== revision || disposed) return false;
      if (result.response.status !== 200) throw new Error('Invalid verification response.');
      accept(sessionData({response:result.response,data:result.data as WebAdminSession}));
      return true;
    } catch (error) {
      if (current !== revision || disposed) return false;
      update({status:'sms',session:null,error:error instanceof AdminApiFailure && error.status === 401
        ? 'Ο κωδικός είναι λανθασμένος ή έχει λήξει. Για νέο κωδικό, επιστρέψτε στη σύνδεση.'
        : error instanceof AdminApiFailure && error.status === 429
          ? 'Πολλές προσπάθειες. Δοκιμάστε ξανά αργότερα.' : UNAVAILABLE});
      return false;
    } finally { if (current === revision) update({busy:false}); }
  }

  function cancelSms() {
    if (disposed || state.busy || state.status !== 'sms') return;
    ++revision; pendingSms = null;
    update({status:'anonymous',session:null,busy:false,error:null});
  }

  async function logout() {
    if (disposed) return false;
    const current = ++revision;
    pendingSms = null;
    // Invalidate pending reads immediately; a late response cannot restore access.
    update({ status: 'initializing', session: null, busy: true, error: null });
    try {
      const result = await api.POST('/api/admin/auth/logout', mutation);
      if (current !== revision || disposed) return false;
      if (result.response.status !== 204 && result.response.status !== 401) throw new Error('Logout not confirmed.');
      update({ status: 'anonymous', session: null, error: null });
      return true;
    } catch {
      if (current !== revision || disposed) return false;
      update({ status: 'unavailable', session: null, error: 'Δεν επιβεβαιώθηκε η αποσύνδεση. Δοκιμάστε ξανά.' });
      return false;
    } finally { if (current === revision) update({ busy: false }); }
  }

  function expireIfNeeded() {
    if (state.session && Date.parse(state.session.expires_at) <= now()) {
      ++revision;
      update({ status: 'anonymous', session: null, busy: false, error: EXPIRED });
    }
  }

  function invalidateSession(message = EXPIRED) {
    ++revision; pendingSms = null;
    update({ status: 'anonymous', session: null, busy: false, error: message });
  }

  return { subscribe: store.subscribe, getState: () => state, captureSessionGeneration, isSessionCurrent,
    bootstrap, login, verifySms, cancelSms, logout, expireIfNeeded, invalidateSession,
    dispose() { ++revision; pendingSms = null; disposed = true;
      state = { status: 'anonymous', session: null, busy: false, error: null, sessionGeneration: state.sessionGeneration + 1 }; store.set(state); } };
}

export type AdminAuthController = ReturnType<typeof createAdminAuthController>;
