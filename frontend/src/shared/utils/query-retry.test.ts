import { AxiosError, type AxiosResponse } from 'axios';
import { describe, expect, it } from 'vitest';

import { retryQuery } from './query-retry';

function answered(status: number): AxiosError {
  const error = new AxiosError('refused');
  error.response = { status, data: { code: 'x', detail: '' } } as AxiosResponse;
  return error;
}

describe('whether a failed read is asked once more', () => {
  it.each([401, 403, 404, 409, 422, 429])('never asks again after a %i: a refusal is an answer', (status) => {
    expect(retryQuery(0, answered(status))).toBe(false);
  });

  it('asks once more when the server failed or did not answer, and then stops', () => {
    expect(retryQuery(0, answered(500))).toBe(true);
    expect(retryQuery(0, answered(503))).toBe(true);
    expect(retryQuery(0, new AxiosError('Network Error'))).toBe(true);
    expect(retryQuery(0, new Error('boom'))).toBe(true);
    expect(retryQuery(1, answered(500))).toBe(false);
    expect(retryQuery(1, new AxiosError('Network Error'))).toBe(false);
  });
});
