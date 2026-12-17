# Third-party notices

This product includes software developed by third parties. The notices below
are required by the licences of the packages named; the full dependency tree
and its licences are checked in CI by `scripts/check_licences.py` (playbook 9,
"Dependency licences").

## shadcn/ui (MIT License)

The colour theme in `src/styles/theme.css` and the styling of the primitives in
`src/components/ui/` are adapted from shadcn/ui (https://ui.shadcn.com), its
neutral theme and its new-york components.

Copyright (c) 2023 shadcn

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

## Passkey provider names (community list, no licence published)

A new passkey is named after its provider ("Windows Hello", "Google Password
Manager", "1Password") from the community-sourced list at
https://github.com/passkeydeveloper/passkey-authenticator-aaguids
(`aaguid.json`, fetched 2026-09-19). The names only, not the icons, are
vendored in `backend/apps/identity/data/passkey_aaguid_names.tsv`, whose
header records the commit. The repository publishes no licence, so no notice
is required; this credit is a courtesy, and the list is used only for the one
purpose its README names: naming passkeys in a person's own passkey list.
Provider and product names belong to their owners.

## Adding a package that needs attribution

When a new `@sebgroup/*` package is installed, add it to the list above; the
CI licence gate fails until it is listed. Other Apache-2.0 packages with a
`NOTICE` file are listed here as well when they are shipped to end users.
