import type { MessageKey } from '@/shared/i18n';

// Brand constants (playbook 7.2). The product name is a setting because the
// same build is white-labelled per tenant later; the backend owns the value
// (`PRODUCT_NAME`) and the frontend mirrors it at build time.
export const productName: string = process.env.NEXT_PUBLIC_PRODUCT_NAME ?? 'Compliance Watch';

// Where a person writes about their data and about a vulnerability. Both are
// settings of the build with no default: the organisation that runs the
// service names its own addresses, and the sign-in screen shows a row only
// for an address that is set.
const setting = (value: string | undefined): string | null => (value === undefined || value.trim() === '' ? null : value.trim());
export const privacyContact: string | null = setting(process.env.NEXT_PUBLIC_PRIVACY_CONTACT);
export const securityContact: string | null = setting(process.env.NEXT_PUBLIC_SECURITY_CONTACT);

// The accessible name of the wordmark: the product's name.
export const logoNameKey: MessageKey = 'brand.logoName';
