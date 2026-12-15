import type { Metadata } from 'next';

import { SignInScreen } from '@/components/auth/SignInScreen';
import { createT, defaultLocale } from '@/shared/i18n';

// Rendered on the server in the default language, as the screen is: no person is known yet.
export const metadata: Metadata = { title: createT(defaultLocale)('auth.signIn.title') };

export default async function SignInPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const { returnTo, error } = await searchParams;
  return <SignInScreen returnTo={returnTo} error={error} />;
}
