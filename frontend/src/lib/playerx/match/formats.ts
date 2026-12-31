import type {Field,Format} from './types.ts';

// CFA Grassroots 2026/27. The senior match uses the club's 105 × 65 m
// layout. Coordinates stop on the painted line. Goals use clear openings.
export const formats:Format[]=[5,7,9,11];
export function fieldFor(size:Format):Field{
  switch(size){
    case 5:return {size,x:20,z:10,goal:1.5,bar:2};
    case 7:return {size,x:22.5,z:20,goal:2.5,bar:2};
    case 9:return {size,x:30,z:20,goal:2.5,bar:2};
    case 11:return {size,x:52.5,z:32.5,goal:3.66,bar:2.44};
    default:throw new RangeError('Expected 5, 7, 9 or 11 per side');
  }
}
