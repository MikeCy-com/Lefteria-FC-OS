// The same-origin API stamps private, no-store responses with an HTTP Date.
// Start the budget before sending. Charge the full round trip and the rounding
// of the server timestamp, so a late reply can only reduce the usable time.
export type WorldClock = Readonly<{sent:number; wall:number; upper:number}>;

export function responseClock(sent:number,wall:number,date:string|null):WorldClock|null {
  if(!date)return null;
  const stamp=Date.parse(date);
  if(!Number.isFinite(stamp)||new Date(stamp).toUTCString()!==date)return null;
  const clock={sent,wall,upper:stamp+1000};
  return continuous(clock) ? clock : null;
}

// A changed device clock or time asleep can invalidate consent. Neither can
// move a deadline forward, even on browsers whose performance clock can pause.
export function continuous(clock:WorldClock, tick=performance.now()):boolean {
  const elapsed=tick-clock.sent;
  return elapsed>=0 && Math.abs(Date.now()-clock.wall-elapsed)<2000;
}
export function serverNow(clock:WorldClock,tick=performance.now()):number {
  return clock.upper+(tick-clock.sent);
}
export function deadline(clock:WorldClock,stamp:number):number {
  return Number.isFinite(stamp) ? clock.sent+(stamp-clock.upper) : -Infinity;
}
