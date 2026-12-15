import { AuthPanel } from '@/components/auth/AuthFrame';
import { buttonVariants } from '@/components/ui/Button';
import { createT, defaultLocale } from '@/shared/i18n';
import { entraSignInHref } from '@/shared/navigation/sign-in';
import { cn } from '@/shared/utils/cn';

// Sign in (SEB edition, backend-dotnet/PORTING.md): one action, which leaves
// for Entra ID with a page load. The API is its own backend for frontend: it
// runs the sign-in, sets the HttpOnly session cookie and sends the person back
// to `returnTo`, the page they asked for, which this screen received from the
// api client or the session gate (shared/navigation/sign-in.ts). A refused
// sign-in comes back here with `error`: `no_access` when Entra ID signed the
// person in but they hold no role in this service, anything else when the
// sign-in itself did not go through. The screen never asks the API whether
// there is a session, so it can never send itself round in a loop. It renders
// on the server, in the default language (no person is known yet), so the
// action is in the first byte.

const t = createT(defaultLocale);

/** The values arrive from the address bar as they were typed: anything but one string is ignored. */
type Param = string | string[] | undefined;

const one = (value: Param): string | null => (typeof value === 'string' ? value : null);

export function SignInScreen({ returnTo, error: errorParam }: { returnTo?: Param; error?: Param }) {
  const error = one(errorParam);
  const failure = error === null ? null : error === 'no_access' ? t('auth.signIn.noAccess') : t('auth.signIn.failed');
  return (
    <AuthPanel aria-labelledby="sign-in-title">
      <h1 id="sign-in-title" className="mb-2">
        {t('auth.signIn.title')}
      </h1>
      <p className="mb-5 text-muted">{t('auth.signIn.lede')}</p>
      {failure === null ? null : (
        <p role="alert" className="mb-4 text-meta text-negative" data-sign-in-error={error}>
          {failure}
        </p>
      )}
      {/* A plain link: the API answers it with a redirect to Entra ID, which the router must not fetch ahead. */}
      <a href={entraSignInHref(one(returnTo))} className={cn(buttonVariants({ variant: 'primary' }), 'w-full no-underline')}>
        {t('auth.signIn.button')}
      </a>
    </AuthPanel>
  );
}
