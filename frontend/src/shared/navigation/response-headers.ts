// The headers the web server puts on what it answers (next.config.ts reads these rules).
// They live here, as plain data, so a unit test can pin them.

/** The request header in which the web server hands a page's nonce to its render (src/proxy.ts, app/layout.tsx). */
export const NONCE_HEADER = 'x-nonce';

/**
 * The content policy (review 2026-11-11 S-12): the app loads nothing from another
 * origin and calls nothing on another origin, so everything is 'self'.
 *
 * Scripts: no inline script runs unless it carries the nonce of the page it is in.
 * The web server makes a nonce for every page it answers (src/proxy.ts) and Next puts
 * it on its own scripts and on the scripts they load, which 'strict-dynamic' then
 * trusts; next-themes gets it for the one script it writes (app/providers.tsx). A
 * nonce exists only for a page rendered for that request, so every page is rendered
 * per request and none is prerendered when the build runs (Next.js docs, Content
 * Security Policy, https://nextjs.org/docs/app/guides/content-security-policy,
 * fetched 2026-12-15; measured the same day on the production build: a page's first
 * byte moved from 1.6 ms to 4.8 ms at the median, 2.0 ms to 9.2 ms at the 95th
 * percentile). Without a nonce, which is every answer that is not a page, scripts are
 * 'self' alone.
 *
 * Styles stay 'unsafe-inline': Next, next-themes and the component library write
 * style attributes, which no nonce covers. `next dev` alone needs eval (React's dev
 * call stacks and fast refresh). object-src, base-uri and form-action close the ways
 * a stray script or markup could load a plugin, rebase links or post a form
 * elsewhere. Nothing frames the app and the app frames nothing: one click on a
 * framed page could approve or sign off.
 */
export function contentSecurityPolicy(development: boolean, nonce?: string): string {
  const scripts = nonce === undefined ? "'self'" : `'self' 'nonce-${nonce}' 'strict-dynamic'`;
  return [
    "default-src 'self'",
    `script-src ${scripts}${development ? " 'unsafe-eval'" : ''}`,
    "style-src 'self' 'unsafe-inline'",
    "img-src 'self' data:",
    "font-src 'self'",
    "connect-src 'self'",
    "frame-src 'none'",
    "object-src 'none'",
    "base-uri 'self'",
    "form-action 'self'",
    "frame-ancestors 'none'",
  ].join('; ');
}

export interface HeaderRule {
  source: string;
  headers: { key: string; value: string }[];
}

/**
 * Every rule, in the order Next applies them: a later rule overrides an earlier one
 * for the same header on the same path (Next.js docs, headers, fetched 2026-12-15).
 * The content policy here has no nonce: it is what an answer that is not a page
 * carries. On a page the web server's own header, with the page's nonce, takes its
 * place (src/proxy.ts; measured on the production build, 2026-12-15).
 *
 * X-Frame-Options is frame-ancestors for browsers that predate it.
 * Cross-Origin-Opener-Policy keeps a site that opens us out of this browsing context
 * group. It allows one popup: the step-up, where the person signs in again with
 * Entra ID (StepUpProvider.tsx). A popup keeps its opener only while the pages it
 * shows do not sever it themselves (MDN, Cross-Origin-Opener-Policy, fetched
 * 2026-12-15), so /step-up-done, where it lands and reports back, is served with
 * unsafe-none; it posts to this origin only and closes.
 *
 * HSTS names this host only. Browsers ignore it over plain HTTP, so local runs are
 * unaffected. Permissions-Policy denies what no screen uses, WebAuthn included:
 * sign-in and step-up are Entra ID's, on its own pages.
 *
 * None of these rules reaches an answer passed on from the API: it leaves with the
 * API's own headers alone (measured on the production build, 2026-12-15). A rule
 * for /api here would promise what it does not do, so there is none; the API sets
 * its own Cache-Control.
 */
export function responseHeaderRules(development: boolean): HeaderRule[] {
  return [
    {
      source: '/:path*',
      headers: [
        { key: 'Content-Security-Policy', value: contentSecurityPolicy(development) },
        { key: 'X-Frame-Options', value: 'DENY' },
        { key: 'Cross-Origin-Opener-Policy', value: 'same-origin-allow-popups' },
        { key: 'Strict-Transport-Security', value: 'max-age=31536000' },
        { key: 'X-Content-Type-Options', value: 'nosniff' },
        { key: 'Referrer-Policy', value: 'strict-origin-when-cross-origin' },
        {
          key: 'Permissions-Policy',
          value: 'camera=(), microphone=(), geolocation=(), payment=(), usb=(), publickey-credentials-get=(), publickey-credentials-create=()',
        },
      ],
    },
    { source: '/step-up-done', headers: [{ key: 'Cross-Origin-Opener-Policy', value: 'unsafe-none' }] },
  ];
}
