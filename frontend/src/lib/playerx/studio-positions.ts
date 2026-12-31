export const positions={
  goalkeeper:'Τερματοφύλακας',defender:'Κεντρικός αμυντικός',fullback:'Πλάγιος αμυντικός',
  midfielder:'Μέσος',winger:'Εξτρέμ',striker:'Επιθετικός'
};
export type Position=keyof typeof positions;
export const roles=Object.keys(positions) as Position[];
export function isPosition(value:unknown):value is Position {
  return typeof value==='string'&&Object.hasOwn(positions,value);
}

