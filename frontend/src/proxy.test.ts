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

  it('leaves a page of the app alone', () => {
    const page = proxy(request('/watch', { headers: { cookie: '' } }));
    expect(page.headers.get('x-middleware-next')).toBe('1');
    expect(page.headers.get('Cache-Control')).toBeNull();
  });
});
