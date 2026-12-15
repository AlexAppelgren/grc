# Compliance Watch frontend. Multi-stage, non-root, production Next server
# (playbook 2.3, 12; DECISIONS D-16: container-only, nothing Railway-specific).
# Build context is the frontend/ directory.
#
# Every stage names Node 22.23.2 (CLAUDE.md section 4) by digest, so a rebuild of the same
# commit gets the same base and a new upstream image arrives as a reviewed Dependabot pull
# request (`docker` ecosystem in .github/dependabot.yml), never silently (review L-12).

FROM node:22.23.2-alpine@sha256:b6f26b36c8ff49624cfdac716b8ea1138d606df02586a77d364bb5536a634f85 AS deps
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund

FROM node:22.23.2-alpine@sha256:b6f26b36c8ff49624cfdac716b8ea1138d606df02586a77d364bb5536a634f85 AS builder
WORKDIR /app
ENV NEXT_TELEMETRY_DISABLED=1
COPY --from=deps /app/node_modules ./node_modules
COPY . .
# Build-time settings, so the image is per environment for these only.
# NEXT_PUBLIC_* values are inlined into the browser's code. The API_INTERNAL_*
# three stay on the server: where it passes /api on to, which the build refuses
# to run without, and the largest body and longest silence it lets through
# (next.config.ts; empty means its default).
ARG NEXT_PUBLIC_PRODUCT_NAME="Compliance Watch"
# Whom to write to about privacy and about a vulnerability, shown under the
# sign-in screen. Empty means no row: the organisation running the service
# names its own addresses.
ARG NEXT_PUBLIC_PRIVACY_CONTACT=""
ARG NEXT_PUBLIC_SECURITY_CONTACT=""
# The build a person runs, sent with their feedback: the release or commit the
# deploy builds. Empty means the package's version (next.config.ts).
ARG APP_VERSION=""
ARG API_INTERNAL_URL=""
ARG API_INTERNAL_MAX_BODY_BYTES=""
ARG API_INTERNAL_TIMEOUT_MS=""
ENV NEXT_PUBLIC_PRODUCT_NAME=$NEXT_PUBLIC_PRODUCT_NAME
ENV NEXT_PUBLIC_PRIVACY_CONTACT=$NEXT_PUBLIC_PRIVACY_CONTACT NEXT_PUBLIC_SECURITY_CONTACT=$NEXT_PUBLIC_SECURITY_CONTACT
ENV APP_VERSION=$APP_VERSION
ENV API_INTERNAL_URL=$API_INTERNAL_URL API_INTERNAL_MAX_BODY_BYTES=$API_INTERNAL_MAX_BODY_BYTES API_INTERNAL_TIMEOUT_MS=$API_INTERNAL_TIMEOUT_MS
# next.config.ts switches to `output: 'standalone'` on this flag.
ENV NEXT_OUTPUT_STANDALONE=1
RUN npm run build:tokens && npm run build

FROM node:22.23.2-alpine@sha256:b6f26b36c8ff49624cfdac716b8ea1138d606df02586a77d364bb5536a634f85 AS runner
WORKDIR /app
ENV NODE_ENV=production NEXT_TELEMETRY_DISABLED=1 PORT=3000 HOSTNAME=0.0.0.0
# The runtime needs node alone: the standalone server is plain JavaScript. The npm that
# node:alpine bundles carries its own dependency tree (tar, brace-expansion, pacote and
# friends) whose advisories failed the first container scan (2026-09-19) although no
# code of ours ever runs it. Removing it takes the findings and the attack surface away.
# Alpine's security updates come first: the base tag lags them (zlib 1.3.2-r1 for
# CVE-2026-85091, 2026-10-08), as the backend image already does.
RUN apk upgrade --no-cache \
    && rm -rf /usr/local/lib/node_modules /usr/local/bin/npm /usr/local/bin/npx /opt/yarn* /usr/local/bin/yarn /usr/local/bin/yarnpkg
# `output: 'standalone'` emits a self-contained server.js; it is what
# `next start` becomes for a standalone build (Next.js deployment docs), so the
# image runs it directly instead of shipping the whole node_modules tree.
COPY --from=builder --chown=node:node /app/public ./public
COPY --from=builder --chown=node:node /app/.next/standalone ./
COPY --from=builder --chown=node:node /app/.next/static ./.next/static
USER node
EXPOSE 3000
# The image has no curl; Node's own fetch asks the server for a file it serves itself,
# without the API. The platform's own checks (Cloud Run's probes, infra/gcp/run.tf) decide
# what happens to an instance; this is for whoever runs the image with Docker alone.
HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
    CMD ["node", "-e", "fetch('http://127.0.0.1:' + (process.env.PORT || 3000) + '/robots.txt').then(r => process.exit(r.ok ? 0 : 1), () => process.exit(1))"]
CMD ["node", "server.js"]
