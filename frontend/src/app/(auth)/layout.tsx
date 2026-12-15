import type { Metadata } from 'next';
import type { ReactNode } from 'react';

import { AuthFrame } from '@/components/auth/AuthFrame';

// The auth route group: the sign-in screen and the page a step-up ends on,
// outside the organisation shell and its session gate.
//
// `referrer: no-referrer` for the whole group: these pages are where Entra ID
// sends a person back to, and no request leaving them should carry their
// address, with the page to return to or a failure code in it.
export const metadata: Metadata = { referrer: 'no-referrer' };

export default function AuthLayout({ children }: { children: ReactNode }) {
  return <AuthFrame>{children}</AuthFrame>;
}
