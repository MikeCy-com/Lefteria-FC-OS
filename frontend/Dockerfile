FROM node:24-alpine3.24@sha256:0a86784c21bbebb1d901d01fcfb06659da580c0d7e81a712d93e4fa2fb3a89f0 AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
RUN npm run check && npm run build && npm prune --omit=dev --no-audit --no-fund

# Alpine 3.24 ships Node 24 linked to the system OpenSSL libraries.
FROM node:24-alpine3.24@sha256:0a86784c21bbebb1d901d01fcfb06659da580c0d7e81a712d93e4fa2fb3a89f0 AS packages
COPY --from=runtime-tools /assemble.sh /assemble.sh
RUN sh /assemble.sh web

FROM scratch AS runtime
COPY --from=packages /rootfs/ /
WORKDIR /app
ENV NODE_ENV=production HOST=0.0.0.0 PORT=3000
COPY --from=build --chown=1000:1000 /app/package.json ./package.json
COPY --from=build --chown=1000:1000 /app/build ./build
COPY --from=build --chown=1000:1000 /app/node_modules ./node_modules
USER node
RUN node -e "require('node:assert/strict').equal(process.getuid(),1000); if(process.versions.node.split('.')[0]!=='24'||!process.config.variables.node_shared_openssl)process.exit(1); require('node:crypto').randomUUID()"
EXPOSE 3000
CMD ["node", "build"]