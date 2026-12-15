// Test support: the wire shapes many tests answer with, built once. Each
// builder takes the fields a test cares about; the rest are the plain
// defaults every copy of it used.

/** The session `GET /me` answers for a screen test: an organisation in Stockholm, the reader's permissions. */
export function session(permissions: readonly string[] = [], timeZone = 'Europe/Stockholm') {
  return { user: { locale: 'en' }, organisation: { timezone: timeZone }, roles: [], platformRoles: [], permissions: [...permissions] };
}
