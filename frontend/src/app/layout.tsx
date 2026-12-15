import type { Metadata, Viewport } from 'next';
import { headers } from 'next/headers';
import type { ReactNode } from 'react';

import { Providers } from '@/app/providers';
import { productName } from '@/shared/brand';
import { defaultLocale } from '@/shared/i18n';
import { NONCE_HEADER } from '@/shared/navigation/response-headers';

import '@/styles/globals.css';

// No page is for a search engine: the SEB edition runs on SEB's internal
// network only, and robots.txt turns every crawler away too.
export const metadata: Metadata = {
  title: { default: productName, template: `%s · ${productName}` },
  robots: { index: false, follow: false },
};

// viewport-fit=cover makes env(safe-area-inset-*) real on iPhone, so the tab
// bar clears the home indicator and the gutter clears the notch
// (design/system/navigation.md 7). Width and scale are written out rather
// than left to Next's defaults. Never a maximum scale: zoom stays (WCAG 1.4.4).
export const viewport: Viewport = { width: 'device-width', initialScale: 1, viewportFit: 'cover' };

// `lang` comes from the UI language (I18N-02). Phase 0 has no session, so it
// is the configured default; Phase 1 reads the user's language.
//
// The nonce is the page's own, made by the web server for this request
// (src/proxy.ts). Reading it here is also what makes every page render per
// request, which a nonce needs (shared/navigation/response-headers.ts).
export default async function RootLayout({ children }: { children: ReactNode }) {
  const locale = defaultLocale;
  const nonce = (await headers()).get(NONCE_HEADER) ?? undefined;
  return (
    <html lang={locale} suppressHydrationWarning>
      <body>
        <Providers locale={locale} nonce={nonce}>{children}</Providers>
      </body>
    </html>
  );
}
