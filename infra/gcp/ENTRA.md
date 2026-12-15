# Entra ID app registration (SEB edition)

People sign in to Compliance Watch with SEB's Entra ID. There are no passwords in the app
and no client secret in the default setup. This page lists what SEB's Entra
administrators configure. Each step was checked against Microsoft's current
documentation on 2026-12-15; the sources are listed at the end and in `VERIFICATION.md`.

Placeholders: `<host>` is `app_host` (Terraform), `<tenant-id>` is SEB's directory
(tenant) ID, and `<client-id>` is the application (client) ID this registration gets.

## 1. Register the application

1. In the Microsoft Entra admin center, go to **Entra ID → App registrations → New
   registration**. This needs at least the Cloud Application Administrator role.
2. Supported account types: **Accounts in this organizational directory only** (single
   tenant). The app rejects a token whose `tid` is not `ENTRA_TENANT_ID`.
3. Platform **Web**, redirect URI `https://<host>/api/v1/auth/callback`. The backend's
   OpenID Connect handler uses that callback path, with the authorization code flow and
   PKCE.
   - The redirect URI must be `https`, is case-sensitive and can be at most 256
     characters.
4. Front-channel logout URL: `https://<host>/api/v1/auth/signed-out`.
5. Under **Authentication**, leave **ID tokens** and **Access tokens** (implicit grant)
   unticked. The app uses the code flow only.
6. Record the **Application (client) ID** and the **Directory (tenant) ID**. They go into
   Terraform as `entra_client_id` and `entra_tenant_id`.

## 2. Token claims

The backend reads these claims from the ID token at sign-in:

| Claim | Used for |
|---|---|
| `oid` | The person's identity |
| `tid` | Checked against `ENTRA_TENANT_ID` |
| `email` or `preferred_username` | The person's email |
| `name` | Their display name |
| `roles` | Their app roles |
| `acrs` | The step-up context |
| `auth_time` | When they last authenticated |

Under **Token configuration → Add optional claim → ID**, add:

- `auth_time`. Step-up freshness (`STEP_UP_FRESHNESS_MINUTES`) is measured from it.
  Without it, every step-up counts as stale.
- `acrs`. The app requests the context explicitly at step-up, so the claim comes back
  either way. Opting in also lets Conditional Access add it opportunistically, which saves
  a round trip.
- `email`. For members of the tenant it is sent only when requested, through this
  optional claim or the `email` scope (which the app also asks for).

## 3. App roles: the seven system roles and the two platform roles

Under **App roles → Create app role**, create one role per system role:

- Allowed member types: **Users/Groups**.
- Value: exactly as below. A value cannot contain spaces.
- Enabled.

Migration `0003_seb_edition.sql` maps each value to its role through
`entra_app_role = 'ComplianceWatch.' || key`.

| Value | Display name | Description (from the role's usage note) |
|---|---|---|
| `ComplianceWatch.admin` | Admin | Runs the organisation: members, roles, security, integrations. Not a case worker. |
| `ComplianceWatch.compliance_officer` | Compliance officer | Triages changes, assesses, proposes to the library, manages vocabularies. |
| `ComplianceWatch.owner` | Owner | Owns obligations and works the cases that touch them. |
| `ComplianceWatch.approver` | Approver | Signs off cases and approves regulatory scope and applicability decisions. Never the requester. |
| `ComplianceWatch.contributor` | Contributor | Adds assessment input, actions and evidence on cases they are asked to help with. |
| `ComplianceWatch.reader` | Reader | Reads everything, changes nothing. |
| `ComplianceWatch.auditor` | Auditor | Reads everything, exports and the AI log included. |
| `ComplianceWatch.library_editor` | Library editor (platform) | Reviews proposals and curates the shared library in the console. |
| `ComplianceWatch.platform_admin` | Platform admin (platform) | Manages tenants, agent definitions, support access and system health. |

Assignment:

1. Go to **Enterprise apps → Compliance Watch → Properties** and set **Assignment
   required?** to **Yes**. People with no assignment cannot sign in.
2. Under **Users and groups**, assign SEB's groups to the roles.
3. Grant tenant-wide admin consent once. User consent is not available when assignment is
   required.

Entra ID then sends a `roles` claim for each assigned role in the ID token. One caveat:
an app role assigned to a group that contains a service principal is not emitted. That
does not affect people.

Four-eyes still applies inside the app. The approver of a case is never its requester,
whatever roles Entra ID grants.

## 4. Step-up: a Conditional Access authentication context

Approvals, sign-off, footprint changes, exports, role and security changes all ask for a
fresh, stronger sign-in. The app requests the context named by `STEP_UP_AUTH_CONTEXT`
(Terraform `step_up_auth_context`, default `c1`) in the `claims` parameter,
`{"id_token":{"acrs":{"essential":true,"value":"c1"}}}`, together with `max_age=0`. It
then accepts the step-up only if `acrs` contains that value and `auth_time` is fresh.

SEB's Conditional Access administrator:

1. Goes to **Entra ID → Conditional Access → Authentication contexts** and creates
   one (IDs `c1` to `c99` are available). An example name is "Compliance Watch step-up".
   Use the same ID in Terraform.
2. Creates a Conditional Access policy targeting that authentication context, requiring
   what SEB wants for a high-risk action, for example phishing-resistant MFA
   (authentication strength), and a sign-in frequency of "every time" if SEB uses it.
3. Needs Microsoft Entra ID P1 for Conditional Access.

Leaving a context with no policy is unsafe. Microsoft issues a requested `acrs` value with
no policy assigned to it, so the step-up would then prove nothing beyond a fresh sign-in.

## 5. Expose an API (for tools that call the API as a person)

Under **Expose an API**:

1. Set the **Application ID URI** to the default `api://<client-id>`. That is
   Terraform's `entra_api_audience` default.
2. Add a scope, for example `ComplianceWatch.Access`:
   - Who can consent: **Admins only**.
   - State: **Enabled**.
   - The API requires only that a person's token carries a scope (`scp`). Such a caller
     gets that person's own permissions, read-only, and is never stepped up.
3. In the **Manifest**, set `api.requestedAccessTokenVersion` to `2`. The API validates
   the v2 issuer, `https://login.microsoftonline.com/<tenant-id>/v2.0`. A v1 access
   token (issuer `sts.windows.net`) is refused.

Tools that call the API as themselves (machine callers) also present Entra ID access
tokens. Each one needs a `machine_principal` row with issuer `entra` and subject equal to
its application ID. The API reads that from `azp` or `appid`.

## 6. The federated credential: no client secret

The API's Cloud Run service account proves the app's identity to Entra ID with its own
Google ID token. That is workload identity federation, so the app holds no client secret.
This is the default (`entra_client_secret_mode = false`, which sets
`ENTRA_FEDERATED_CREDENTIAL=true`). The backend requests the Google ID token with the
audience `api://AzureADTokenExchange` and sends it as the `client_assertion` of the
token request.

Under **Certificates & secrets → Federated credentials → Add credential**, choose
scenario **Other issuer**:

| Field | Value |
|---|---|
| Issuer | `https://accounts.google.com` |
| Subject identifier | The API service account's **unique ID** (numeric): `terraform output api_service_account_unique_id`. Not its email |
| Audience | `api://AzureADTokenExchange` |
| Name | `gcp-cw-api-<environment>`. This name cannot be changed later |

The same credential through Microsoft Graph, with the app's **object** ID:

```bash
az rest --method POST \
  --uri 'https://graph.microsoft.com/v1.0/applications/<object-id>/federatedIdentityCredentials' \
  --body '{"name":"gcp-cw-api-prod","issuer":"https://accounts.google.com","subject":"<api SA unique id>","audiences":["api://AzureADTokenExchange"]}'
```

Things to know:

- The subject must match exactly. A wrong subject is accepted when the credential is
  created, and the token exchange then fails without saying why.
- No wildcards are allowed.
- An app can have at most 20 federated credentials, enough for one per environment.

**Only if SEB cannot use the federated credential:** set
`entra_client_secret_mode = true`. Terraform then creates a Secret Manager secret
`cw-entra-client-secret` with no version. An administrator adds the Entra client secret as
its first version by hand, and the API reads it as `ENTRA_CLIENT_SECRET`. Nothing in this
repository creates or stores a secret value.
The API reads the version `entra_client_secret_version` names (default 1), never `latest`.
When the secret is renewed, add the new value as a new version, raise that number and apply.

## Sources (fetched 2026-12-15)

- Federated credentials, Google Cloud as the external issuer:
  https://learn.microsoft.com/en-us/entra/workload-id/workload-identity-federation-create-trust
- App roles and the `roles` claim:
  https://learn.microsoft.com/en-us/entra/identity-platform/howto-add-app-roles-in-apps
- Requiring assignment:
  https://learn.microsoft.com/en-us/entra/identity-platform/howto-restrict-your-app-to-a-set-of-users
- Authentication context (`acrs`, c1 to c99, the claims request, licence):
  https://learn.microsoft.com/en-us/entra/identity-platform/developer-guide-conditional-access-authentication-context
- Optional claims (`auth_time`, `acrs`, `email`):
  https://learn.microsoft.com/en-us/entra/identity-platform/optional-claims-reference
- Exposing an API and its scopes:
  https://learn.microsoft.com/en-us/entra/identity-platform/quickstart-configure-app-expose-web-apis
- Redirect URI rules: https://learn.microsoft.com/en-us/entra/identity-platform/reply-url
