/** Resolve an existing deep link against the currently authorized page sections.
 * Presentation only: a hidden/visible section never grants API access. */
export function resolveWorkspaceSection<T extends string>(
  hash:string, allowed:readonly T[], fallback:T, aliases:Readonly<Record<string,T>>={}
):T {
  const key=hash.startsWith('#')?hash.slice(1):hash;
  const requested=Object.hasOwn(aliases,key)?aliases[key]:key;
  return allowed.find(section=>section===requested)??allowed.find(section=>section===fallback)??allowed[0]??fallback;
}

/** Match one tool, including its section. Other filters may coexist on the page. */
type WorkspaceLocation = Pick<URL,'href' | 'pathname' | 'hash'> & { searchParams: Pick<URLSearchParams,'get'> };

export function workspaceLinkMatches(href: string, page: WorkspaceLocation, hash = page.hash) {
  const target = new URL(href,page.href);
  if (target.pathname !== page.pathname) return false;
  if (target.hash && target.hash !== hash) return false;
  return [...target.searchParams].every(([key,value]) => page.searchParams.get(key) === value);
}
