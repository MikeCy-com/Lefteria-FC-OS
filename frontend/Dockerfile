FROM node:24-trixie-slim@sha256:fc3d17e5f2086c620cceb5410af6a7b1e44e6e3079865fbd991101784c896fe6 AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
RUN npm run check && npm run build && npm prune --omit=dev --no-audit --no-fund

# Use a signed Node 24 runtime linked against the vendor's shared OpenSSL.
FROM registry.access.redhat.com/hi/core-runtime:latest-builder@sha256:8f5dac7be11c036cec13a1c02ed1ac9e2f885e50b69060f1dec8329558b0f66e AS packages
USER 0:0
COPY --from=runtime-tools /assemble.sh /assemble.sh
RUN bash /assemble.sh web \
    && ! grep -Eq '^(node:|[^:]*:[^:]*:1000:)' /runtime/etc/passwd /runtime/etc/group \
    && echo 'node:x:1000:1000:Node:/app:/bin/bash' >> /runtime/etc/passwd \
    && echo 'node:x:1000:' >> /runtime/etc/group

FROM scratch AS runtime
COPY --from=packages /runtime/ /
WORKDIR /app
ENV NODE_ENV=production HOST=0.0.0.0 PORT=3000
COPY --from=build --chown=1000:1000 /app/package.json ./package.json
COPY --from=build --chown=1000:1000 /app/build ./build
COPY --from=build --chown=1000:1000 /app/node_modules ./node_modules
USER node
RUN node -e "require('node:assert/strict').equal(process.getuid(),1000); if(process.versions.node.split('.')[0]!=='24'||!process.config.variables.node_shared_openssl)process.exit(1); require('node:crypto').randomUUID()"
EXPOSE 3000
CMD ["node", "build"]
