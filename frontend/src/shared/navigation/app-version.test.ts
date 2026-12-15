import { readFileSync } from 'node:fs';
import { join } from 'node:path';

import { describe, expect, it } from 'vitest';

import { appVersionOf } from './app-version';

describe('the version a build names itself by', () => {
  it('is what the deploy set', () => {
    expect(appVersionOf({ APP_VERSION: '4f2c9d1', npm_package_version: '0.1.0' })).toBe('4f2c9d1');
    expect(appVersionOf({ APP_VERSION: ' 2026.12.1 ', npm_package_version: '0.1.0' })).toBe('2026.12.1');
  });

  it('falls back to the package version when the deploy set nothing, an empty build argument included', () => {
    expect(appVersionOf({ npm_package_version: '0.1.0' })).toBe('0.1.0');
    expect(appVersionOf({ APP_VERSION: '', npm_package_version: '0.1.0' })).toBe('0.1.0');
    expect(appVersionOf({})).toBe('');
  });

  it('reaches the image build: the Dockerfile takes APP_VERSION as an argument and hands it to the build', () => {
    const dockerfile = readFileSync(join(process.cwd(), 'Dockerfile'), 'utf8');
    const builder = dockerfile.slice(dockerfile.indexOf('AS builder'), dockerfile.indexOf('AS runner'));
    expect(builder).toMatch(/^ARG APP_VERSION=""$/m);
    expect(builder).toMatch(/^ENV APP_VERSION=\$APP_VERSION$/m);
    expect(builder.indexOf('ENV APP_VERSION=')).toBeLessThan(builder.indexOf('npm run build'));
  });
});
