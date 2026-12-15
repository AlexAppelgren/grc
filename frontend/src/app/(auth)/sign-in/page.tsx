import { SignInScreen } from '@/components/auth/SignInScreen';

export default async function SignInPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const { returnTo, error } = await searchParams;
  return <SignInScreen returnTo={returnTo} error={error} />;
}
