/** Canonical game identity adapts to the shared, presentation-only footballer. */
import type {Actor} from './football-iq-engine.ts';
import type {FootballResources} from '../football/resources.ts';
import {createFootballPlayers,type FootballPlayer} from '../football/players.ts';
import {playerXBoots} from '../playerx/boots.ts';

export type FootballAthlete=FootballPlayer&{actor:Actor};
export {poseFootballPlayer as poseFootballAthlete} from '../football/players.ts';

export function createFootballAthletes(resources:FootballResources){
  const make=createFootballPlayers(resources,playerXBoots);
  return (actor:Actor):FootballAthlete=>({
    ...make({id:actor.id,kit:actor.attacker?'home':'away'}),actor,
  });
}
