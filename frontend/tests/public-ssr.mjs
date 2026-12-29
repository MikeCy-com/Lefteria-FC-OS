import { existsSync, readFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import { fileURLToPath } from 'node:url';
import { compile } from 'svelte/compiler';

const sourceRoot = new URL('../src/', import.meta.url).href;
const fixture = source => ({ url: 'data:text/javascript,' + encodeURIComponent(source), shortCircuit: true });

// Give Node the virtual SvelteKit modules needed by the public routes. Keep
// application code, including shared TypeScript dependencies, on disk.
export function installPublicSsr({ pathname = '/', origin, privateExports = '' } = {}) {
  const url = new URL(pathname, 'https://fixture.test').href;
  return registerHooks({
    resolve(specifier, context, next) {
      if (specifier === '$app/env') return fixture('export const browser = false;');
      if (specifier === '$app/state') return fixture(`
        export const page = {
          url: new URL(${JSON.stringify(url)}),
          data: { websitePages: { lefteria_fc: [], lefteria_fc_academy: [] } }
        };
      `);
      if (specifier === '$app/navigation') return fixture(`
        function clientOnly() { throw new Error('Unexpected navigation during SSR'); }
        export { clientOnly as goto, clientOnly as invalidate, clientOnly as refreshAll };
      `);
      if (specifier === '$app/env/private' && origin)
        return fixture('export const INTERNAL_API_ORIGIN = ' + JSON.stringify(origin) + ';' + privateExports);
      if (specifier.startsWith('.') && context.parentURL?.startsWith(sourceRoot) && !/\.[a-z]+$/i.test(specifier)) {
        const candidate = new URL(specifier + '.ts', context.parentURL);
        if (existsSync(candidate)) return next(candidate.href, context);
      }
      return next(specifier, context);
    },
    load(url, context, next) {
      if (url.endsWith('.css')) return { format: 'module', source: 'export {};', shortCircuit: true };
      if (url.endsWith('.svelte')) {
        const filename = fileURLToPath(url);
        const component = compile(readFileSync(filename, 'utf8'), { filename, generate: 'server' });
        return { format: 'module', source: component.js.code, shortCircuit: true };
      }
      return next(url, context);
    }
  });
}
