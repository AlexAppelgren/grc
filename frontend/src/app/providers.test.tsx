// @vitest-environment node
import { renderToString } from 'react-dom/server';
import { describe, expect, it } from 'vitest';

import { Providers } from './providers';

// The one inline script the app writes itself is next-themes', which sets the theme
// before the first paint. The content policy runs it only with the page's nonce.

describe('the providers around every page', () => {
  it("puts the page's nonce on the theme script", () => {
    const html = renderToString(
      <Providers locale="en" nonce="bm9uY2U=">
        <p>{'page'}</p>
      </Providers>,
    );
    const scripts = html.match(/<script[^>]*>/g) ?? [];
    expect(scripts).toHaveLength(1);
    expect(scripts[0]).toContain('nonce="bm9uY2U="');
    expect(html).toContain('<p>page</p>');
  });
});
