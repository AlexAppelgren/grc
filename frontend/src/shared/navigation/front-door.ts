import { SIGN_IN } from './sign-in';

// The SEB edition runs on SEB's internal network only and has no public page
// (docs/seb/SPEC.md 1): the address the public page had, /welcome, and the
// root for a browser that carries no session both go to the app's sign-in,
// answered by the server before any script runs (src/proxy.ts). A browser that
// says it carries a session gets the app at /, whose gate still asks the API.

export interface FrontDoorMove {
  to: string;
  /** 308 for an address that is gone for good, 307 where the answer turns on the session. */
  status: 307 | 308;
}

const OLD_PUBLIC_PAGE = '/welcome';

export function frontDoor(path: string, signedIn: boolean): FrontDoorMove | null {
  if (path === OLD_PUBLIC_PAGE || path.startsWith(`${OLD_PUBLIC_PAGE}/`)) return { to: SIGN_IN, status: 308 };
  if (path === '/' && !signedIn) return { to: SIGN_IN, status: 307 };
  return null;
}
