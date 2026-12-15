import { describe, expect, it } from 'vitest';

import { createT } from './index';
import { problemCodeText } from './problem-text';

describe('problemCodeText', () => {
  it('says a known code in the reader\'s language', () => {
    expect(problemCodeText('stale_write', createT('en'))).toBe('Someone changed this first. Reload and make your change again.');
    expect(problemCodeText('stale_write', createT('sv'))).toBe('Någon annan ändrade detta först. Ladda om och gör din ändring igen.');
    expect(problemCodeText('rate_limited', createT('sv'))).toBe('Det blev för många förfrågningar på kort tid. Vänta en stund och försök igen.');
  });

  it('has nothing for a code whose detail names the one thing that was wrong, nor for a name that is not a code', () => {
    expect(problemCodeText('validation_error', createT('en'))).toBeUndefined();
    expect(problemCodeText('unknown_key', createT('sv'))).toBeUndefined();
    expect(problemCodeText('toString', createT('en'))).toBeUndefined();
    expect(problemCodeText('', createT('en'))).toBeUndefined();
  });
});
