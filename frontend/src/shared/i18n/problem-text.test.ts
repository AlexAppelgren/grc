import { describe, expect, it } from 'vitest';

import { createT } from './index';
import { fieldErrorText, problemCodeText, problemText, serverLineText } from './problem-text';

const en = createT('en');
const sv = createT('sv');

describe('problemCodeText', () => {
  it('says a known code in the reader\'s language', () => {
    expect(problemCodeText('stale_write', en)).toBe('Someone changed this first. Reload and make your change again.');
    expect(problemCodeText('stale_write', sv)).toBe('Någon annan ändrade detta först. Ladda om och gör din ändring igen.');
    expect(problemCodeText('rate_limited', sv)).toBe('Det blev för många förfrågningar på kort tid. Vänta en stund och försök igen.');
  });

  it('has nothing for a code the catalog does not hold, nor for a name that is not a code', () => {
    expect(problemCodeText('some_new_code', en)).toBeUndefined();
    expect(problemCodeText('toString', en)).toBeUndefined();
    expect(problemCodeText('', en)).toBeUndefined();
  });
});

describe('problemText', () => {
  it('says a code that means one thing by its catalog sentence alone, whatever the server wrote', () => {
    expect(problemText({ code: 'stale_write', detail: 'Someone changed this gap since you read it.' }, sv)).toBe('Någon annan ändrade detta först. Ladda om och gör din ändring igen.');
  });

  it('says a refused value in the reader\'s language and keeps the server\'s line, which names the limit', () => {
    const refused = { code: 'validation_error', detail: 'A name is at most 200 characters.', errors: [{ field: 'name', code: 'too_long', detail: 'A name is at most 200 characters.' }] };
    expect(problemText(refused, sv)).toBe('En text är kortare eller längre än tillåtet. Serverns svar: ”A name is at most 200 characters.”');
    expect(problemText(refused, en)).toBe('A text is shorter or longer than allowed. The server’s answer: “A name is at most 200 characters.”');
  });

  it('reads each rule the API names by its own sentence', () => {
    const said = (rule: string) => problemText({ code: 'validation_error', detail: '', errors: [{ field: 'f', code: rule }] }, en);
    expect(said('required')).toBe('A value that is needed is missing.');
    expect(said('blank')).toBe('A value that is needed is missing.');
    expect(said('length')).toBe('A text is shorter or longer than allowed.');
    expect(said('out_of_range')).toBe('A number or a date is outside what is allowed.');
    expect(said('negative')).toBe('A number or a date is outside what is allowed.');
    expect(said('duplicate')).toBe('The same value was given twice.');
    expect(said('too_many')).toBe('There are more entries than allowed.');
    expect(said('enum')).toBe('A value is not one of those that can be chosen.');
    expect(said('unknown_key')).toBe('A value is not one of those that can be chosen.');
  });

  it('says a refused value plainly when the server named no rule the catalog knows', () => {
    expect(problemText({ code: 'validation_error', detail: 'Pick an item or describe a new one, not both.' }, sv)).toBe('Ett värde du angav godtogs inte. Serverns svar: ”Pick an item or describe a new one, not both.”');
    expect(problemText({ code: 'validation_error', detail: 'Odd.', errors: [{ field: 'f', code: 'both_or_neither' }] }, en)).toBe('A value you gave was not accepted. The server’s answer: “Odd.”');
    expect(problemText({ code: 'validation_error', detail: '', errors: ['not an entry', null] }, en)).toBe('A value you gave was not accepted.');
    expect(problemText({ code: 'validation_error', detail: '', errors: [{ field: 'f', code: 'toString' }] }, en)).toBe('A value you gave was not accepted.');
  });

  it('says an unknown key and a step that cannot be taken, each with the server\'s line', () => {
    expect(problemText({ code: 'unknown_key', detail: "'nope' is not a tag." }, sv)).toBe("Ett värde du valde finns inte i listan det ska komma från. Det kan ha tagits bort eller bytt namn. Serverns svar: ”'nope' is not a tag.”");
    expect(problemText({ code: 'invalid_transition', detail: 'Only a closed or risk-accepted gap can be reopened.' }, sv)).toBe('Det steget går inte att ta från där detta står nu. Ladda om för att se var det står. Serverns svar: ”Only a closed or risk-accepted gap can be reopened.”');
    expect(problemText({ code: 'invalid_transition', detail: '' }, en)).toBe('That step cannot be taken from where this stands now. Reload to see where it stands.');
  });

  it('has nothing for a code the catalog does not hold', () => {
    expect(problemText({ code: 'some_new_code', detail: 'Server says.' }, en)).toBeUndefined();
  });
});

describe('serverLineText', () => {
  it('says only the codes raised for many reasons, so a list of kept refusals keeps the server\'s sentence for the rest', () => {
    expect(serverLineText({ code: 'invalid_transition', detail: 'This proposal was already decided.' }, sv)).toBe('Det steget går inte att ta från där detta står nu. Ladda om för att se var det står. Serverns svar: ”This proposal was already decided.”');
    expect(serverLineText({ code: 'not_found', detail: 'This obligation is no longer offered for this legal entity.' }, sv)).toBeUndefined();
  });
});

describe('fieldErrorText', () => {
  it('says one entry of a 422 by its rule, with the server\'s line when it wrote one', () => {
    expect(fieldErrorText({ code: 'required', detail: 'Give the unit a name.' }, sv)).toBe('Ett värde som behövs saknas. Serverns svar: ”Give the unit a name.”');
    expect(fieldErrorText({ code: 'required' }, sv)).toBe('Ett värde som behövs saknas.');
    expect(fieldErrorText({ detail: 3 }, en)).toBe('A value you gave was not accepted.');
  });
});
