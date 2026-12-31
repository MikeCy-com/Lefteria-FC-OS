/**
 * Load the canonical scene independently of its optional PlayerX practice venue.
 * Graded sessions never import the venue. Only venue failures are recoverable:
 * failure of the main renderer still follows its existing unavailable path.
 */
export function loadSceneModules<S,V>(practice:boolean,loadScene:()=>Promise<S>,loadVenue:()=>Promise<V>):Promise<[S,V|undefined]>{
  return Promise.all([
    loadScene(),
    practice ? Promise.resolve().then(loadVenue).catch(()=>undefined) : undefined
  ]);
}
