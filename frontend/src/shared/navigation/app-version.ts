/**
 * The version a build names itself by: APP_VERSION when the deploy sets it (a
 * release or a commit), else the package's version. The image build passes
 * APP_VERSION as an argument whose default is empty, so an empty value counts
 * as not set.
 */
export function appVersionOf(env: Readonly<Record<string, string | undefined>>): string {
  const set = env.APP_VERSION?.trim() ?? '';
  return set !== '' ? set : (env.npm_package_version ?? '');
}
