const positions: Record<string, string> = {
  goalkeeper: 'Τερματοφύλακας',
  defender: 'Αμυντικός',
  midfielder: 'Μέσος',
  forward: 'Επιθετικός'
};

export function positionLabel(position: string) {
  const name = position.trim();
  return positions[name.toLowerCase()] ?? (name || 'Δεν έχει οριστεί');
}
