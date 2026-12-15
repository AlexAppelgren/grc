'use client';

import { RouteError, type RouteErrorProps } from '@/components/ui/RouteError';

// A screen below this point threw while it rendered: the layout around it stays, and this takes the screen's place.
export default function ErrorPage(props: RouteErrorProps) {
  return <RouteError {...props} />;
}
