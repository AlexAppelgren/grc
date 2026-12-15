import type { ReactNode } from 'react';

import { Logo } from '@/components/shell/Logo';
import { privacyContact, productName, securityContact } from '@/shared/brand';
import { createT, defaultLocale } from '@/shared/i18n';

const t = createT(defaultLocale);

const ABOUT_LINK = 'font-semibold underline';

function Contact({ label, address }: { label: string; address: string }) {
  return (
    <>
      <dt>{label}</dt>
      <dd>
        <a href={`mailto:${address}`} className={ABOUT_LINK}>
          {address}
        </a>
      </dd>
    </>
  );
}

// What the service is and who it is for, rendered on the server under every
// auth screen, so it reads in the first byte whatever the panel above is
// still waiting for. The SEB edition has no public page to link to. Whom to
// write to about privacy and security is a setting; unset, no row shows.
function About() {
  return (
    <footer aria-labelledby="auth-about-title" className="mt-8 border-t border-line pt-4 text-meta text-muted">
      <h2 id="auth-about-title" className="microlabel mb-1.5">
        {t('auth.about.title')}
      </h2>
      <p className="mb-3">{t('auth.about.body', { product: productName })}</p>
      {privacyContact !== null || securityContact !== null ? (
        <dl className="grid grid-cols-[max-content_1fr] gap-x-4 gap-y-1">
          {privacyContact !== null ? <Contact label={t('auth.about.privacy')} address={privacyContact} /> : null}
          {securityContact !== null ? <Contact label={t('auth.about.security')} address={securityContact} /> : null}
        </dl>
      ) : null}
    </footer>
  );
}

// The auth surface (design/screens/auth-*.html): no side rail, the wordmark
// above one centred panel of at most 440px.
export function AuthFrame({ children }: { children: ReactNode }) {
  return (
    <div className="grid min-h-screen justify-items-center px-4 pt-7 pb-20 md:pt-12">
      <div className="w-full max-w-[440px]">
        <Logo className="mx-auto mb-7 block h-auto w-[150px] text-fg" />
        <main>{children}</main>
        <About />
      </div>
    </div>
  );
}

export function AuthPanel({ children, ...rest }: { children: ReactNode } & React.HTMLAttributes<HTMLElement>) {
  return (
    <section className="rounded-card border border-line bg-surface p-6" {...rest}>
      {children}
    </section>
  );
}

export function StepKicker({ children }: { children: ReactNode }) {
  return <p className="microlabel mb-1.5 text-muted">{children}</p>;
}
