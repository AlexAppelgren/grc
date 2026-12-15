import { NextResponse, type NextRequest } from 'next/server';

import { API_MAX_BODY_BYTES, bodyRefusal } from '@/shared/navigation/api-body';
import { frontDoor } from '@/shared/navigation/front-door';
import { holdsSession } from '@/shared/navigation/session-marker';

// What the web server answers before the app does: a body the API must never be
// handed, and the front door (shared/navigation/front-door.ts), which sends the
// old public page and a signed-out root to sign-in.
export function proxy(request: NextRequest): NextResponse {
  // The API's paths: next.config.ts passes them on to the API. Only a body the API must
  // never be handed is answered here.
  //
  // An answer passed on from the API leaves with the API's own headers and nothing else:
  // neither a header set here nor a header rule in next.config.ts reaches it (measured on
  // the production build, 2026-12-15). So "keep no copy" on what the API answers has to be
  // said by the API. The one answer this server writes itself under /api says it here.
  if (request.nextUrl.pathname.startsWith('/api/')) {
    const refusal = bodyRefusal(request.headers.get('content-length'), request.headers.get('transfer-encoding'), API_MAX_BODY_BYTES);
    return refusal === null
      ? NextResponse.next()
      : NextResponse.json(refusal, { status: refusal.status, headers: { 'Content-Type': 'application/problem+json', 'Cache-Control': 'no-store' } });
  }
  const move = frontDoor(request.nextUrl.pathname, holdsSession(request.cookies));
  if (move === null) return NextResponse.next();
  const target = request.nextUrl.clone();
  target.pathname = move.to;
  target.search = '';
  const response = NextResponse.redirect(target, move.status);
  // The root's answer turns on the session cookie, so no shared cache may keep it.
  if (move.status === 307) response.headers.set('Cache-Control', 'private, no-cache');
  return response;
}

// Everything but the build's own files.
export const config = { matcher: ['/((?!_next/).*)'] };
