export type MatchCandidate = {id:string;name:string};
export type MatchBallot = {
  fixture_id:string;players:MatchCandidate[];voting_open:boolean;closes_at:string|null;
  my_vote_player_id:string|null;total_votes:number;winner:(MatchCandidate & {votes:number})|null;
};
function record(value:unknown): value is Record<string,unknown> {
  return !!value && typeof value==='object' && !Array.isArray(value);
}
function validCandidate(value:unknown): value is MatchCandidate {
  return record(value) && typeof value.id==='string' && value.id.trim().length>0 &&
    typeof value.name==='string' && value.name.trim().length>0;
}
function count(value:unknown): value is number {
  return typeof value==='number' && Number.isSafeInteger(value) && value>=0;
}
function validWinner(value:unknown,total:number): value is MatchCandidate & {votes:number} {
  return record(value) && count(value.votes) && value.votes<=total && validCandidate(value);
}
export function readMatchBallot(value:unknown,fixtureId:string):MatchBallot {
  if (!record(value) || value.fixture_id!==fixtureId || typeof value.voting_open!=='boolean' ||
    !Array.isArray(value.players) || !value.players.every(validCandidate) ||
    new Set(value.players.map(p=>p.id)).size!==value.players.length ||
    !(value.closes_at===null || typeof value.closes_at==='string' && Number.isFinite(Date.parse(value.closes_at))) ||
    !(value.my_vote_player_id===null || typeof value.my_vote_player_id==='string') || !count(value.total_votes))
    throw new Error('Η ψηφοφορία αγώνα δεν επαληθεύτηκε.');
  const winner=value.winner;
  if (winner!==null && (!validWinner(winner,value.total_votes) || value.voting_open))
    throw new Error('Το αποτέλεσμα της ψηφοφορίας δεν επαληθεύτηκε.');
  return {fixture_id:fixtureId,players:value.players,voting_open:value.voting_open,closes_at:value.closes_at,
    my_vote_player_id:value.my_vote_player_id,total_votes:value.total_votes,
    winner};
}
