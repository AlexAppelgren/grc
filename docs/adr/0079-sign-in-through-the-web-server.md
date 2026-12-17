# ADR 0079 — People sign in through the web server, and the API only checks their token

**Date:** 2026-12-17 · **Status:** accepted, not built (Alex, in chat, 2026-12-16: "sign-in has to go through the node.js server" and "Yes we need to use Entra and MFA for login of people, and of course it should be secure"; 2026-12-17: "it should be User -> frontend app -> Entra -> user signs in -> Entra -> front end app. The api should be api <-> Entra (just to get pk information etc)" and "that needs to be left as a placeholder"; D-159; amends ADR 0072 items 1, 2 and 5 for the SEB edition)

## Context

ADR 0072 made the API the backend for frontend: the API runs the Entra ID code flow, keeps
the session and gives the browser its cookie. Alex wants the Node.js web server, which every
person already reaches first, to own sign-in, and the API to talk to Entra ID only to read
its public signing keys. Alex also proposed client credentials in place of the code flow.
Client credentials give an app-only token with no person in it, so they cannot sign a
person in, and MFA cannot apply to them. They stay for machines.

SEB has not said what its tokens look like. Alex cannot share one, so the token is a
placeholder in this decision.

## Decision

1. **The web server is the backend for frontend.** The Next.js standalone server (Node.js)
   runs the authorization code flow with PKCE against SEB's Entra ID tenant as a
   confidential client. It proves itself with a federated credential of its own service
   account, with no secret. The flow is: the person opens the app, the web server sends
   them to Entra ID, they sign in with MFA under SEB's Conditional Access policy, Entra ID
   sends them back to the web server with a one-time code, and the web server redeems the
   code with Entra ID directly. No token reaches the browser: the web server keeps the
   session on the server and gives the browser one HttpOnly, Secure, host-only cookie.
2. **The API holds no sign-in flow and no session for people.** The web server calls the
   API with the person's token as a bearer token on each call. The API checks the token
   itself: the signature against Entra ID's published signing keys, the issuer, the tenant,
   the audience (the API, never the web server) and the expiry. It talks to Entra ID only to
   read the OpenID metadata and the signing keys, and it caches them. It never trusts a
   header that names a person.
3. **The rules for people stay.** ADR 0072 items 3 and 4 still hold: a person is found by
   the object id only, system roles come from the token's app roles, a token with no app
   role is refused and ends the person's sessions, and a step-up is a fresh sign-in under
   the authentication context. The web server starts that fresh sign-in; the API checks
   the context and the sign-in time in the token it receives.
4. **SEB's token is a placeholder.** Its issuer, format and claims are not known (O-24). The
   claims ADR 0072 reads (`oid`, `tid`, `roles`, `acrs`, `auth_time`, an address) are the
   working assumption. The API reads them in one place, so a token of another shape
   changes that place and its tests, not the routes.
5. **Machines do not change.** Agents call the API with a Google ID token of their own
   service account (ADR 0074). A tool of SEB's own calls it with an app-only Entra ID token
   from the client credentials flow. Neither passes through the web server.
6. **Sessions sit in PostgreSQL** under a database role of the web server's own, `cw_web`,
   which reaches the session table and nothing else. The key that encrypts the cookie is
   wrapped by Cloud KMS in production, as ADR 0072 item 5 said for the API.

## Consequences

- None of this is built. Today the API is the backend for frontend, as ADR 0072 says, and
  `docs/seb/ARCHITECTURE.md` section 3 shows that flow as built and this one as the target.
- The web server becomes a trust boundary that holds tokens. It needs the same hardening
  as the API: its own service account, the content security policy, no token in logs, and
  the session limits of SPEC section 4.1.
- The work: the flow and the session in the web server, bearer checks in the API, the
  `cw_web` role and its grants, the web server's federated credential and its Entra ID
  redirect address in Terraform and `infra/gcp/ENTRA.md`, and the sign-in and step-up
  journeys, which keep signing in through the test OpenID Connect provider that plays Entra ID.
- The architecture drawing shows the target: the person's round trip through Entra ID, the
  API's lookup of signing keys, and the token marked as a placeholder.
