// The headers the web server puts on what it answers (next.config.ts reads these rules).
// They live here, as plain data, so a unit test can pin them.

/**
 * The content policy (review 2026-11-11 S-12): the app loads nothing from another
 * origin and calls nothing on another origin, so everything is 'self'. Inline scripts
 * and styles stay allowed because Next and next-themes write them. `next dev` alone
 * needs eval (React's dev call stacks and fast refresh). object-src, base-uri and
 * form-action close the ways a stray script or markup could load a plugin, rebase
 * links or post a form elsewhere. Nothing frames the app and the app frames nothing:
 * one click on a framed page could approve or sign off.
 */
export function contentSecurityPolicy(development: boolean): string {
  return [
    "default-src 'self'",
    `script-src 'self' 'unsafe-inline'${development ? " 'unsafe-eval'" : ''}`,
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
 * What the API answers is one person's data at one moment, so no browser and no
 * proxy on the way may keep it: every /api answer is no-store.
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
    { source: '/api/:path*', headers: [{ key: 'Cache-Control', value: 'no-store' }] },
  ];
}
