// Retain the challenge only for this form's lifetime. Resending a signup as a
// login would replace the pending registration on the server.
export type Challenge =
  | { kind: 'phone'; body: { phone: string } }
  | { kind: 'signup'; body: { phone: string; first_name: string; last_name: string; birthday: string } };

export function phoneNumber(value: string) {
  const clean = value.replace(/[ ()-]/g, '');
  if (!/^\+?[0-9]+$/.test(clean) || clean.startsWith('+00') || value.length > 80) return null;
  let digits = clean.replace(/^(?:\+|00)/, '');
  // The shared SMS parser treats any eight digits as local. Never let it
  // silently change the destination when an international prefix was typed.
  if (digits.length === 8) {
    if (clean !== digits) return null;
    digits = '357' + digits;
  }
  return /^[1-9][0-9]{7,14}$/.test(digits) ? '+' + digits : null;
}

export function prepareChallenge(raw: string, signup?: { first: string; last: string; birthday: string },
  today = new Date().toISOString().slice(0, 10)): Challenge | string {
  const phone = phoneNumber(raw);
  if (!phone) return 'Γράψε 8 ψηφία για Κύπρο ή τον πλήρη αριθμό με κωδικό χώρας.';
  if (!signup) return { kind: 'phone', body: { phone } };
  const first_name = signup.first.trim(), last_name = signup.last.trim(), birthday = signup.birthday;
  if ([first_name, last_name].some(name => !name || name.length > 60 || /\p{Cc}/u.test(name)))
    return 'Συμπλήρωσε το όνομα και το επώνυμό σου.';
  const date = new Date(birthday + 'T00:00:00Z');
  if (!/^\d{4}-\d{2}-\d{2}$/.test(birthday) || birthday < '0001-01-01' || birthday > today ||
    !Number.isFinite(date.getTime()) || date.toISOString().slice(0, 10) !== birthday)
    return 'Έλεγξε την ημερομηνία γέννησής σου.';
  return { kind: 'signup', body: { phone, first_name, last_name, birthday } };
}

export function waitSeconds(value: string | null, now = Date.now()) {
  const seconds = value && /^\d+$/.test(value) ? Number(value) : Math.ceil((Date.parse(value || '') - now) / 1000);
  return Number.isSafeInteger(seconds) && seconds > 0 ? Math.min(seconds, 86400) : 60;
}
