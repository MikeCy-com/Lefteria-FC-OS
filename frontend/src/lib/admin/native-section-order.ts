import type { NativeSectionDefinition } from '../public/website-pages';

export function fixed(row: NativeSectionDefinition) {
  return row.required && !row.movable;
}

export function canMove(rows: NativeSectionDefinition[], from: number, to: number) {
  return from !== to && !!rows[from] && !!rows[to] && !fixed(rows[from]) && !fixed(rows[to]);
}

export function nextSlot(rows: NativeSectionDefinition[], from: number, direction: -1 | 1) {
  for (let i=from+direction; i>=0 && i<rows.length; i+=direction) {
    if (canMove(rows,from,i)) return i;
  }
  return -1;
}

// Move among editable slots. On team pages the middle workflow stays
// anchored, but the two surrounding sections can trade places.
export function moveSlots<T>(rows: NativeSectionDefinition[], items: T[], from: number, to: number) {
  if (items.length!==rows.length || !canMove(rows,from,to)) return null;
  const slots=rows.flatMap((row,i)=>fixed(row)?[]:[i]);
  const movable=slots.map(i=>items[i]);
  const [picked]=movable.splice(slots.indexOf(from),1);
  movable.splice(slots.indexOf(to),0,picked);
  const result=[...items];
  slots.forEach((slot,i)=>result[slot]=movable[i]);
  return result;
}
