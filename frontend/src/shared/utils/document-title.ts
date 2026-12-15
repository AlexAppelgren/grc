'use client';

import { useEffect } from 'react';

import { productName } from '@/shared/brand';

/** The tab's title for a screen: its own name, then the product's. */
export function documentTitle(title: string): string {
  return `${title} · ${productName}`;
}

/**
 * Names the browser tab after the screen while it is mounted, so tabs, the history and a
 * screen reader's first words tell one screen from another, and puts the product's name
 * back when the screen goes. Screens render in the person's language on the client, so
 * the title is set here and not through the route's metadata. `undefined` leaves the
 * title alone, for a screen that does not know its name yet.
 */
export function useDocumentTitle(title: string | undefined): void {
  useEffect(() => {
    if (title === undefined || title.length === 0) return undefined;
    document.title = documentTitle(title);
    return () => {
      document.title = productName;
    };
  }, [title]);
}
