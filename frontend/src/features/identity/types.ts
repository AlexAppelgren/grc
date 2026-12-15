// The identity feature's names. Shapes are aliases over the generated schemas
// in src/types/api.generated.ts where the SEB edition keeps them; a local
// definition remains only where the generator cannot express the shape yet,
// each with a one-line reason.

import type { components } from '@/types/api.generated';

type Schemas = components['schemas'];

/** A vocabulary row as the API sends it: key and kind, and the label in the user's language. */
export type RoleRef = Schemas['VocabRef'];

/** The one organisation the SEB edition serves: its name and the timezone its local day is read in. */
export interface MeOrganisation {
  id: string;
  name: string;
  timezone: string;
}

// Local until the .NET OpenAPI export replaces api.generated.ts: /me names the
// organisation instead of the tenant (SEB edition), the roles are keys set
// from Entra ID app roles (backend-dotnet Modules/Me/Me.cs), and the bank
// switch, the enrolment session and the passkey count are gone with passkeys
// and tenants.
export type Me = Omit<Schemas['Me'], 'tenant' | 'contexts' | 'enrolmentPending' | 'passkeyCount' | 'roles' | 'platformRoles'> & {
  organisation: MeOrganisation;
  /** The keys of the person's roles. Screens decide from `permissions`, never from these. */
  roles: string[];
  platformRoles: string[];
};
export type MeUpdate = Schemas['MePatch'];

export type UserSession = Schemas['SessionOut'];
