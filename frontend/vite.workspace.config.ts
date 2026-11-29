// Preview-workspace dev server only: the repo's vite.config.ts plus the public preview host.
import { readFileSync } from 'node:fs';
import { defineConfig, mergeConfig } from 'vite';
import base from './vite.config.ts';

const origin = new URL(process.env.ORIGIN || 'http://127.0.0.1:3000');
const secure = origin.protocol === 'https:';
const apiOrigin = process.env.INTERNAL_API_ORIGIN || 'http://127.0.0.1:8001';
const tlsCert = process.env.LEFTERIA_DEV_TLS_CERT;
const tlsKey = process.env.LEFTERIA_DEV_TLS_KEY;

export default mergeConfig(base, defineConfig({
  plugins: [{
    name: 'lefteria-workspace-forwarded-host',
    configureServer(server) {
      // The ingress forwards an internal cluster Host; present the public preview host instead.
      server.middlewares.use((req, _res, next) => {
        if (req.headers['x-forwarded-host'] === origin.host) req.headers.host = origin.host;
        next();
      });
    }
  }],
  server: {
    host: '0.0.0.0',
    port: Number(process.env.PORT || 3000),
    strictPort: true,
    // The ingress forwards an internal cluster Host header (suffix set in scripts/workspace/workspace.conf).
    allowedHosts: [origin.hostname, 'localhost', '127.0.0.1', ...(process.env.LEFTERIA_WEB_EXTRA_ALLOWED_HOSTS || '').split(',').filter(Boolean)],
    https: tlsCert && tlsKey ? { cert: readFileSync(tlsCert), key: readFileSync(tlsKey) } : undefined,
    hmr: secure ? { protocol: 'wss', host: origin.hostname, clientPort: origin.port === '' ? 443 : Number(origin.port) } : undefined,
    proxy: {
      '/api': { target: apiOrigin, changeOrigin: false }
    }
  }
}));
