// Offline only. Render public distribution settings for one or both platforms.
// No store requests, signing, uploads, edits to a live configuration or key material.
import { readFileSync, mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseEnv } from 'node:util';
import { pathToFileURL } from 'node:url';
import { destinations } from '../../frontend/src/lib/server/footvers-launch.ts';

export function prepare(input) {
  function flag(key) {
    const value = input[key] ?? 'false';
    if (!['false', 'true'].includes(value)) throw Error('Use true or false for ' + key);
    return value === 'true';
  }
  const club = input.PUBLIC_ORIGIN;
  const app = input.FOOTVERS_APP_ORIGIN;
  const appleId = input.FOOTVERS_APP_STORE_ID ?? '';
  const clubId = input.CLUBOS_APP_STORE_ID ?? '';
  const prefix = input.FOOTVERS_APP_ID_PREFIX ?? '';
  const fingerprint = input.FOOTVERS_PLAY_SIGNING_SHA256 ?? '';
  const ios = flag('FOOTVERS_APP_STORE_PUBLISHED');
  const android = flag('FOOTVERS_PLAY_PUBLISHED');
  const appleSetup = Boolean(ios || appleId || clubId || prefix);
  const playSetup = Boolean(android || fingerprint);
  const links = destinations({ app, club, appleId, applePublished: appleSetup, playPublished: android });
  if (!links) throw Error('Set distinct canonical PUBLIC_ORIGIN and FOOTVERS_APP_ORIGIN values');
  if (!appleSetup && !playSetup) throw Error('Provide the public identifiers for at least one platform');
  const files = {};
  const association = name => readFileSync(
    new URL('../../native/footvers/associations/' + name + '.template', import.meta.url), 'utf8');
  const host = new URL(app).hostname;
  const issuer = new URL(club).hostname;
  if (host.length > 248 || issuer.length > 248) throw Error('Use hostnames supported by the native clients');
  if (appleSetup) {
    if (!/^[A-Z0-9]{10}$/.test(prefix)) throw Error('Provide the Apple App ID prefix without a dot');
    if (!links.ios || !/^[1-9][0-9]{5,14}$/.test(clubId) || clubId === appleId)
      throw Error('Provide distinct numeric Apple IDs for FootVers and ClubOS');
    files['associations/apple-app-site-association'] = association('apple-app-site-association')
      .replace('APP_ID_PREFIX', prefix);
    files['FootVers.xcconfig'] = [
      'FOOTVERS_HOST = ' + host, 'FOOTVERS_ISSUER = ' + issuer,
      'FOOTVERS_APP_STORE_ID = ' + appleId, ''
    ].join('\n');
    files['ClubOS.xcconfig'] = [
      'CLUB_HOST = ' + issuer, 'FOOTVERS_HOST = ' + host,
      'FOOTVERS_APP_STORE_ID = ' + appleId, 'CLUBOS_APP_STORE_ID = ' + clubId,
      'FOOTVERS_APP_STORE_PUBLISHED = ' + (ios ? 'YES' : 'NO'), ''
    ].join('\n');
  }
  if (playSetup) {
    if (!/^(?:[\da-f]{64}|(?:[\da-f]{2}:){31}[\da-f]{2})$/i.test(fingerprint))
      throw Error('Provide the SHA-256 fingerprint for the FootVers Play app signing certificate');
    const digest = fingerprint.toUpperCase().replaceAll(':','').match(/../g).join(':');
    files['associations/assetlinks.json'] = association('assetlinks.json')
      .replace('PLAY_APP_SIGNING_CERTIFICATE_SHA256', digest);
    files['android.properties'] = [
      'clubHost=' + issuer, 'footversHost=' + host, 'footversIssuer=' + issuer,
      'footversPlaySigningSha256=' + digest, 'footversPlayPublished=' + android, ''
    ].join('\n');
  }
  // The issuer only receives the numeric product ID once its listing is live.
  files['web.env'] = [
    'PUBLIC_ORIGIN=' + club, 'FOOTVERS_APP_ORIGIN=' + app,
    'FOOTVERS_APP_STORE_PUBLISHED=' + ios, 'FOOTVERS_APP_STORE_ID=' + (ios ? appleId : ''), 'FOOTVERS_PLAY_PUBLISHED=' + android, ''
  ].join('\n');
  return files;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  try {
    const [, , settings, out] = process.argv;
    if (!settings || !out || process.argv.length !== 4)
      throw Error('Usage: node deploy/footvers/prepare-launch.mjs <settings-file> <new-directory>');
    const files = prepare(parseEnv(readFileSync(settings, 'utf8')));
    // Require a fresh directory so preparing a change never overwrites existing associations.
    const directory = resolve(out);
    mkdirSync(directory, { mode: 0o700 });
    mkdirSync(join(directory, 'associations'));
    for (const [file, contents] of Object.entries(files))
      writeFileSync(join(directory, file), contents, { flag: 'wx' });
    console.log('Prepared ' + Object.keys(files).join(', ') + '. Review before use. Nothing published.');
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
