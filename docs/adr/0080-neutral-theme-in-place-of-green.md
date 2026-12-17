# ADR 0080 — A neutral theme and one icon set replace SEB's Green design, and the inventory is one view

**Date:** 2026-12-17 · **Status:** accepted (Alex, in chat, 2026-12-16: "the UI should be upgraded to latest shadcnui components and icons.. it looks outdated and oldish now", "Is there a way where we combine obligations and regulations in the same tab?", then "Go ahead, and drop SEB design as that is shit"; D-160; supersedes ADR 0005 and the Green parts of ADRs 0004, 0019 and 0020 for the SEB edition; amends D-05 and D-104)

## Context

The frontend drew its colours, type and spacing from SEB's Green 2023 tokens with a brand
layer of our own (ADRs 0004 and 0005), and its components were our own on Radix
primitives. Alex found the result dated and asked for the look of shadcn/ui and its icons.
The inventory had two tabs, Obligations and Regulations, so a person switched tabs to see
which obligations sit under which regulation.

## Decision

1. **The look is shadcn/ui's neutral theme, in light and dark.** Every colour lives in
   `frontend/src/styles/theme.css`, which maps the product's colour names onto the theme's.
   Three values are darker than the published theme so text and controls pass WCAG AA: the
   muted text in light, and the focus ring in both themes. The type is Geist and Geist Mono.
2. **shadcn/ui is a style source, not a generator.** Its styling is carried into the
   existing Radix-based components (button, field, chip, panel, dialog, sheet, `Pill`), which
   keep their names and variants. No new primitive package comes in. Its MIT notice is in
   `frontend/THIRD_PARTY_NOTICES.md`.
3. **One icon set, lucide.** `Logo.tsx` stays the wordmark.
4. **The rules stay.** Six pill tones only through `Pill`, chosen by slot or kind; the
   typography roles; no string literals in JSX; every string in the catalogs.
5. **The inventory is one view.** `/inventory` groups obligations under their regulation by
   default, each regulation row with its counts (in the library, in scope and, for register
   readers, to decide and open gaps), and "Group by: None" gives the flat list. `GET
   /instruments` takes the obligation filters and returns the counts in a fixed number of
   queries per page (INV-S24).
6. **Packages.** Out: `@sebgroup/green-tokens`, `@fontsource-variable/hanken-grotesk`,
   `@fontsource-variable/noto-sans-mono`, the token build script and `npm run build:tokens`.
   In: `lucide-react` 1.93.0, `@fontsource-variable/geist` 5.3.1 and
   `@fontsource-variable/geist-mono` 5.3.1, exact pins.

## Consequences

- The prototype and screen cards in `design/` still show Green and the two inventory tabs.
  They keep deciding how a screen reads and flows; the look comes from `theme.css`, and the
  inventory's layout comes from this ADR and the inventory's `app.md`.
- The contrast check reads oklch and CIE lab colours, because the browser reports the
  theme's computed colours in those spaces.
- The Windows baseline of the pill gallery screenshot is not redrawn; it needs a Windows
  machine.
