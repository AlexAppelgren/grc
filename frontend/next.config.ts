import type { NextConfig } from 'next';

import { API_MAX_BODY_BYTES } from './src/shared/navigation/api-body';
import { responseHeaderRules } from './src/shared/navigation/response-headers';

// Playbook 2.3 and 8.3: E2E and Docker run a production build. The Docker
// image is built with NEXT_OUTPUT_STANDALONE=1 (see Dockerfile) and runs the
// emitted server.js; everywhere else `next start` serves the normal build,
// because Next refuses `next start` on a standalone output. Nothing
// Railway-specific here (DECISIONS D-16).
// The API behind this origin (D-134, ADR 0068). The browser calls /api/... on the page's
// own host and this server passes each call on to the API at API_INTERNAL_URL, so the
// browser talks to one host: no call is cross-origin, none needs a preflight, and a bank's
// web filter has one host to rate and allow. Deployed, the variable names an address for
// the API that does not pass the edge proxy in front of both hosts: a call that goes back
// through that proxy is refused by it (the outage of 2026-11-12). Read when the build runs. `next dev` falls
// back to the local API; a production build without it stops here, because the app it
// would make could not reach its API.
const apiInternalUrl = process.env.API_INTERNAL_URL ?? (process.env.NODE_ENV === 'development' ? 'http://localhost:8000' : '');
if (!URL.canParse(apiInternalUrl)) throw new Error('API_INTERNAL_URL is not set to an address: the web server passes /api on to it (docs/adr/0068).');
const apiInternal = new URL(apiInternalUrl).origin;
// What this server must not cut short on the way. Left alone, Next cuts a request body it
// passes on at 10 MB and gives up on an answer after 30 s of silence (both measured
// 2026-11-12: an 11 MiB upload and a 35 s wait each answered 500). The API has its own
// limits and refuses in its own words, so these two sit just above them: the body at
// API_MAX_BODY_BYTES, above which src/proxy.ts refuses a call before it is passed on, the
// wait above LLM_DEADLINE_S (180 s), the longest an Ask stream may stay silent.
const apiTimeoutMs = Number(process.env.API_INTERNAL_TIMEOUT_MS) || 200_000;

// The build a person runs, sent with their feedback so the team can reproduce what
// they saw (features/feedback/api.ts): APP_VERSION when the deploy sets it (a release
// or commit), else the package's version. Read when the build runs; it is not a secret.
const appVersion = process.env.APP_VERSION ?? process.env.npm_package_version ?? '';

const nextConfig: NextConfig = {
  env: { NEXT_PUBLIC_APP_VERSION: appVersion },
  output: process.env.NEXT_OUTPUT_STANDALONE === '1' ? 'standalone' : undefined,
  reactStrictMode: true,
  poweredByHeader: false,
  experimental: { proxyClientMaxBodySize: API_MAX_BODY_BYTES, proxyTimeout: apiTimeoutMs },
  // In an agent worktree (scripts/worktree.sh), node_modules is a link to the main
  // checkout, and Turbopack refuses a link that leaves its root ("points out of the
  // filesystem root", 2026-09-19). The worktree slot sets the root to the main checkout,
  // which contains both. Unset everywhere else, so nothing changes outside a worktree.
  ...(process.env.NEXT_TURBOPACK_ROOT ? { turbopack: { root: process.env.NEXT_TURBOPACK_ROOT } } : {}),
  async rewrites() {
    return [{ source: '/api/:path*', destination: `${apiInternal}/api/:path*` }];
  },
  // The headers on every answer, and why each is there: shared/navigation/response-headers.ts.
  async headers() {
    return responseHeaderRules(process.env.NODE_ENV === 'development');
  },
};

export default nextConfig;
