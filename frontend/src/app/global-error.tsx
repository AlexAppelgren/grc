'use client';

import { RouteError, type RouteErrorProps } from '@/components/ui/RouteError';
import { defaultLocale } from '@/shared/i18n';

import '@/styles/globals.css';

// The root layout itself threw, so nothing of it is left: this page brings its own
// document, in the default language, since no session or provider is there to ask.
export default function GlobalError(props: RouteErrorProps) {
  return (
    <html lang={defaultLocale}>
      <body>
        <RouteError {...props} />
      </body>
    </html>
  );
}
