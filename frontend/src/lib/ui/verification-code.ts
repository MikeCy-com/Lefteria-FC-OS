// Treat a complete SMS code as a replacement, even if a digit was selected.
// Never silently truncate a longer number or extract digits from unrelated text.
export function pasteCode(value: string, from: number, to: number, text: string) {
  const digits = text.replace(/[\s-]/g, '');
  if (!/^[0-9]{1,6}$/.test(digits)) return null;
  if (digits.length === 6) return { value: digits, caret: 6 };
  const next = value.slice(0, from) + digits + value.slice(to);
  return next.length <= 6 ? { value: next, caret: from + digits.length } : null;
}
