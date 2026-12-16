// @vitest-environment node
import { NextRequest } from 'next/server';
import { describe, expect, it } from 'vitest';

import { API_MAX_BODY_BYTES } from '@/shared/navigation/api-body';

import { proxy } from './proxy';

const request = (path: string, init?: ConstructorParameters<typeof NextRequest>[1]) => new NextRequest(`http://app.local${path}`, init);

describe('what the web server answers before the app does', () => {
  it('passes a call to the API on untouched, a read and a write', () => {
    expect(proxy(request('/api/v1/auth/me')).headers.get('x-middleware-next')).toBe('1');
    expect(proxy(request('/api/v1/feedback', { method: 'POST', headers: { 'content-length': '12' } })).headers.get('x-middleware-next')).toBe('1');
  });

  it('refuses a body the API must never be handed, and tells every cache to keep no copy of the refusal', async () => {
    const refused = proxy(request('/api/v1/evidence', { method: 'POST', headers: { 'content-length': String(API_MAX_BODY_BYTES + 1) } }));
    expect(refused.status).toBe(413);
    expect(refused.headers.get('Content-Type')).toBe('application/problem+json');
    expect(refused.headers.get('Cache-Control')).toBe('no-store');
    expect(((await refused.json()) as { code: string }).code).toBeTruthy();
  });

  it('lets a page of the app through, with a content policy that names a nonce of its own and hands the render that nonce', () => {
    const page = proxy(request('/watch', { headers: { cookie: '' } }));
    expect(page.headers.get('x-middleware-next')).toBe('1');
    expect(page.headers.get('Cache-Control')).toBeNull();
    const policy = page.headers.get('Content-Security-Policy') ?? '';
    const nonce = /script-src 'self' 'nonce-([A-Za-z0-9+/=]+)' 'strict-dynamic'/.exec(policy)?.[1];
    expect(nonce).toBeTruthy();
    expect(policy).not.toContain("script-src 'self' 'unsafe-inline'");
    // What the render reads: the same nonce, and the policy Next takes it from.
    expect(page.headers.get('x-middleware-request-x-nonce')).toBe(nonce);
    expect(page.headers.get('x-middleware-request-content-security-policy')).toBe(policy);
  });

  it('makes a new nonce for every page, whatever the request says its nonce is', () => {
    const sent = { headers: { 'x-nonce': 'chosen-by-the-caller', 'content-security-policy': "script-src 'unsafe-inline'" } };
    const first = proxy(request('/watch', sent));
    const second = proxy(request('/watch', sent));
    expect(first.headers.get('x-middleware-request-x-nonce')).not.toBe('chosen-by-the-caller');
    expect(first.headers.get('x-middleware-request-x-nonce')).not.toBe(second.headers.get('x-middleware-request-x-nonce'));
    expect(first.headers.get('x-middleware-request-content-security-policy')).toBe(first.headers.get('Content-Security-Policy'));
  });

  it('puts no nonce on an answer that is not a page: a call to the API and a redirect', () => {
    expect(proxy(request('/api/v1/auth/me')).headers.get('Content-Security-Policy')).toBeNull();
    expect(proxy(request('/welcome')).headers.get('Content-Security-Policy')).toBeNull();
  });
});
