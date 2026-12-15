// The identity feature's names: aliases over the API contract's schemas in
// src/types/api.generated.ts, written by generate-types-seb.sh.

import type { components } from '@/types/api.generated';

type Schemas = components['schemas'];

/** A vocabulary row as the API sends it: key and kind, and the label in the user's language. */
export type RoleRef = Schemas['VocabRef'];

/** The one organisation the SEB edition serves: its name and the timezone its local day is read in. */
export type MeOrganisation = Schemas['MeOrganisation'];

/** The signed-in person. Screens decide from `permissions`, never from the role keys. */
export type Me = Schemas['Me'];
export type MeUpdate = Schemas['MePatch'];

export type UserSession = Schemas['SessionOut'];
