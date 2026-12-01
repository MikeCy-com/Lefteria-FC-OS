// Mirror the backend PhoneNumber domain contract for registration and guardian review.
// The server independently validates the signed registration source.
export function canonicalGuardianPhone(raw: string): string {
  if (typeof raw !== 'string' || raw.length > 80 || /[^0-9+ ()-]/.test(raw) ||
      !/^[ ()-]*\+?[0-9 ()-]+$/.test(raw)) return '';
  let digits = raw.replace(/[^0-9]/g, '');
  if (digits.length > 17) return '';
  if (digits.startsWith('00')) {
    if (raw.includes('+')) return '';
    digits = digits.slice(2);
  }
  if (digits.length === 8) digits = '357' + digits;
  return /^[1-9][0-9]{7,14}$/.test(digits) ? digits : '';
}
