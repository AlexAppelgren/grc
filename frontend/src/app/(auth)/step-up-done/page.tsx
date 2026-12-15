import { StepUpDone } from '@/components/auth/StepUpDone';

// The API sends the step-up window here, with `error=<code>` when the fresh sign-in did not go through.
export default async function StepUpDonePage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const { error } = await searchParams;
  return <StepUpDone failed={error !== undefined} />;
}
