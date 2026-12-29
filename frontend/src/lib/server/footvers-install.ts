import qrcode from 'qrcode-generator';
import { clubLauncher, type Distribution } from './footvers-launch.ts';

// Only the server-configured, public app link crosses devices. Do not copy
// the request address, a sign-in return or an individual store listing.
let lastCode: { href: string; image: string } | undefined;

function phoneLink(href: string) {
  if (lastCode?.href === href) return lastCode;
  try {
    const code = qrcode(0, 'M');
    code.addData(href, 'Byte');
    code.make();
    // Four blank modules on each edge. Keep one public code per process.
    const pixels = 6;
    lastCode = { href, image: code.createDataURL(pixels, 4 * pixels) };
    return lastCode;
  } catch {
    // A code generation error must not suppress the direct store actions.
    return { href, image: null };
  }
}

export function installation(origin: string, settings: Distribution) {
  const links = clubLauncher(origin, settings);
  if (!links) return null;
  const { android, ios, open } = links;
  return { android, ios, transfer: android || ios ? phoneLink(open) : null };
}
