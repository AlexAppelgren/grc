import { describe, expect, it } from 'vitest';

import { contentSecurityPolicy, NONCE_HEADER, responseHeaderRules } from './response-headers';

const header = (source: string, key: string) =>
  responseHeaderRules(false)
    .find((rule) => rule.source === source)
    ?.headers.find((h) => h.key === key)?.value;

describe('the headers the web server sends', () => {
  it('lets nothing frame the app and frames nothing itself', () => {
    const policy = contentSecurityPolicy(false);
    expect(policy).toContain("frame-ancestors 'none'");
    expect(policy).toContain("frame-src 'none'");
    expect(policy).not.toContain("frame-ancestors 'self'");
    expect(header('/:path*', 'X-Frame-Options')).toBe('DENY');
    expect(header('/:path*', 'Content-Security-Policy')).toBe(policy);
  });

  it('runs no inline script: a page allows the scripts that carry its nonce and what they load, every other answer its own files alone', () => {
    const page = contentSecurityPolicy(false, 'bm9uY2U=');
    expect(page).toContain("script-src 'self' 'nonce-bm9uY2U=' 'strict-dynamic';");
    expect(contentSecurityPolicy(false)).toContain("script-src 'self';");
    expect(contentSecurityPolicy(true, 'bm9uY2U=')).toContain("script-src 'self' 'nonce-bm9uY2U=' 'strict-dynamic' 'unsafe-eval';");
    for (const policy of [page, contentSecurityPolicy(false), contentSecurityPolicy(true)]) {
      expect(policy.split('; ').find((directive) => directive.startsWith('script-src'))).not.toContain('unsafe-inline');
    }
    expect(NONCE_HEADER).toBe('x-nonce');
  });

  it('allows eval only under next dev', () => {
    expect(contentSecurityPolicy(false)).not.toContain('unsafe-eval');
    expect(contentSecurityPolicy(true)).toContain("'unsafe-eval'");
  });

  it('has no rule for the API, since a header rule does not reach an answer passed on from it', () => {
    expect(responseHeaderRules(false).some((rule) => rule.source.startsWith('/api'))).toBe(false);
  });

  it("keeps the step-up popup's opener on the page it reports back from, after the rule for every path", () => {
    const rules = responseHeaderRules(false);
    expect(header('/:path*', 'Cross-Origin-Opener-Policy')).toBe('same-origin-allow-popups');
    expect(header('/step-up-done', 'Cross-Origin-Opener-Policy')).toBe('unsafe-none');
    expect(rules.findIndex((r) => r.source === '/step-up-done')).toBeGreaterThan(rules.findIndex((r) => r.source === '/:path*'));
  });
});
