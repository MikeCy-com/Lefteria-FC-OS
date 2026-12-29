// Store destinations are derived from distribution identities. Never use a
// URL supplied by the browser, a player callback or an advertising payload.
export const footVersOpenPath = '/app/footvers/open';
const installPath = '/app/footvers/install';
const playProduct = 'https://play.google.com/store/apps/details?id=cy.lefteria.footvers';

export interface Distribution {
  app: string;
  club: string;
  appleId: string;
  applePublished: boolean;
  playPublished: boolean;
}

function productionOrigin(value: string) {
  try {
    const { origin, hostname, protocol, port } = new URL(value);
    return value === origin && protocol === 'https:' && !port && hostname.length <= 253 &&
      hostname.includes('.') && !hostname.endsWith('.invalid') && /\.[a-z]{2,63}$/.test(hostname) &&
      hostname.split('.').every(label => /^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$/.test(label));
  } catch { return false; }
}

export function destinations(settings: Distribution) {
  const { app, club, appleId, playPublished } = settings;
  if (app === club || !productionOrigin(app) || !productionOrigin(club)) return null;
  return {
    open: app + footVersOpenPath,
    android: playPublished === true ? playProduct : null,
    ios: settings.applePublished === true && /^[1-9][0-9]{5,14}$/.test(appleId) ? 'https://apps.apple.com/app/id' + appleId : null
  };
}

export function clubLauncher(origin: string, settings: Distribution) {
  return origin === settings.club ? destinations(settings) : null;
}

// A verified App Link / Universal Link is resolved by the OS before this
// endpoint runs. Only browsers that did not hand it to FootVers reach here.
export function storeFallback(url: URL, request: Request, settings: Distribution): Response {
  const headers = new Headers({
    'Cache-Control': 'private, no-store', 'Referrer-Policy': 'no-referrer',
    'X-Robots-Tag': 'noindex, nofollow, noarchive', 'X-Frame-Options': 'DENY',
    'Vary': 'User-Agent'
  });
  const targets = destinations(settings);
  if (!targets || url.origin !== settings.app || url.pathname !== footVersOpenPath ||
      url.search || url.hash || !['GET', 'HEAD'].includes(request.method)) {
    return new Response(null, {status:410,headers});
  }
  const agent = request.headers.get('user-agent') ?? '';
  const android = /\bAndroid\b/i.test(agent);
  const apple = /\b(iPhone|iPad|iPod)\b/i.test(agent);
  const store = android === apple ? null : android ? targets.android : targets.ios;
  // Explicit fragments prevent a browser inheriting a fragment from a
  // navigated URL. When uncertain, offer the stores on the club origin.
  headers.set('Location', store ? store + '#' : settings.club + installPath + '#choose');
  return new Response(null, {status:302,headers});
}
