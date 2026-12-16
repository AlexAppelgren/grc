import type { AxiosAdapter, InternalAxiosRequestConfig } from 'axios';
import { beforeEach, describe, expect, it } from 'vitest';

import { resetApiForTests } from '@/shared/testing/api-adapter';
import { api, pathOf } from '@/shared/utils/api-client';

import * as org from './api';

// Each wrapper hits its route with its method and body, reads the whole list
// through every page of it, and sends a change's version as If-Match.

interface Call {
  method: string;
  path: string;
  params: unknown;
  body: unknown;
  ifMatch: unknown;
}

interface PageAsked {
  limit: number;
  offset: number;
}

/** `data` answers every call, or is asked per call with the page the call named. */
function server(data: object | ((page: PageAsked) => unknown)): Call[] {
  const calls: Call[] = [];
  const adapter: AxiosAdapter = async (config) => {
    calls.push({
      method: config.method ?? 'get',
      path: pathOf(config),
      params: config.params ?? null,
      body: typeof config.data === 'string' ? JSON.parse(config.data) : null,
      ifMatch: config.headers.get('If-Match') ?? null,
    });
    return { data: typeof data === 'function' ? data(config.params as PageAsked) : data, status: 200, statusText: '200', headers: {}, config: config as InternalAxiosRequestConfig };
  };
  api.defaults.adapter = adapter;
  return calls;
}

describe('organisation api', () => {
  beforeEach(() => {
    resetApiForTests();
  });

  it('reads the units, each entity with its licences, and the products as lists', async () => {
    const calls = server({ items: [{ id: 'x' }], total: 1 });
    expect(await org.listOrgUnits()).toEqual([{ id: 'x' }]);
    expect(await org.listProducts()).toEqual([{ id: 'x' }]);
    expect(calls.map((c) => [c.method, c.path, c.params])).toEqual([
      ['get', '/api/v1/tenant/org-units', { limit: 100, offset: 0 }],
      ['get', '/api/v1/tenant/products', { limit: 100, offset: 0 }],
    ]);
  });

  it('reads the units and the products past the first page, so the 101st is listed and offered too', async () => {
    const rows = Array.from({ length: 230 }, (_, i) => ({ id: `r${i}` }));
    const calls = server(({ limit, offset }) => ({ items: rows.slice(offset, offset + limit), total: rows.length }));
    expect(await org.listOrgUnits()).toEqual(rows);
    expect(await org.listProducts()).toEqual(rows);
    expect(calls.map((c) => [c.path, c.params])).toEqual([
      ['/api/v1/tenant/org-units', { limit: 100, offset: 0 }],
      ['/api/v1/tenant/org-units', { limit: 100, offset: 100 }],
      ['/api/v1/tenant/org-units', { limit: 100, offset: 200 }],
      ['/api/v1/tenant/products', { limit: 100, offset: 0 }],
      ['/api/v1/tenant/products', { limit: 100, offset: 100 }],
      ['/api/v1/tenant/products', { limit: 100, offset: 200 }],
    ]);
  });

  it('creates without a version and changes with the version it was read at', async () => {
    const calls = server({ id: 'x' });
    await org.createOrgUnit({ kind: 'legal_entity', name: 'Bank AB', orgNumber: '', lei: '', countryCode: '' });
    await org.updateOrgUnit('u1', { name: 'Bank AB' }, 3);
    await org.createLicence('u1', { licenceType: 'bank', reference: '', scopeNote: '', issuer: '', number: '', scopeStatement: '' });
    await org.updateLicence('l1', { withdrawnOn: '2026-12-31' }, 4);
    await org.createProduct({ name: 'Custody', description: '', status: 'live' });
    await org.updateProduct('p1', { status: 'retired' }, 5);
    expect(calls.map((c) => [c.method, c.path, c.ifMatch])).toEqual([
      ['post', '/api/v1/tenant/org-units', null],
      ['patch', '/api/v1/tenant/org-units/u1', '"3"'],
      ['post', '/api/v1/tenant/org-units/u1/licences', null],
      ['patch', '/api/v1/tenant/licences/l1', '"4"'],
      ['post', '/api/v1/tenant/products', null],
      ['patch', '/api/v1/tenant/products/p1', '"5"'],
    ]);
    expect(calls[3]?.body).toEqual({ withdrawnOn: '2026-12-31' });
  });

  it('starts a lookup, reads it and applies it by LEI, and reads the authorities', async () => {
    const calls = server({ id: 'job-1' });
    await org.startRegisterLookup('556000-0001');
    await org.getRegisterLookup('job-1');
    await org.applyRegisterLookup('job-1', ['549300EXAMPLEFOND002']);
    await org.listAuthorities();
    expect(calls.map((c) => [c.method, c.path, c.body])).toEqual([
      ['post', '/api/v1/tenant/register-lookups', { query: '556000-0001' }],
      ['get', '/api/v1/tenant/register-lookups/job-1', null],
      ['post', '/api/v1/tenant/register-lookups/job-1/apply', { leis: ['549300EXAMPLEFOND002'] }],
      ['get', '/api/v1/authorities', null],
    ]);
  });

});
