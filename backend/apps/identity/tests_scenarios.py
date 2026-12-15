"""Scenario tests for the identity app (playbook 4.1, Appendix B): one method per
`@integration` scenario in app.md, each carrying its ID. Chunk 1 un-skips ID-S1 to S15,
S18 to S22 and S26 (Alex, 2026-09-19: tests first). ID-S16, S17, S23, S24 and S27 to S29
stay skipped (R2/R3). Never delete a scenario without updating app.md.

ID-S42 to ID-S51 are the SEB edition's scenarios (docs/seb/SPEC.md section 4). They are not
built in Django: xUnit tests named by the same IDs in backend-dotnet prove them, and the
stubs here stay skipped.

Operations exercised (the audit-on-write guard reads these names): openInvitation,
verifyInvitationCode, requestCode, verifyCode, passkeyRegisterOptions, passkeyRegisterVerify,
passkeyAuthenticateOptions, passkeyAuthenticateVerify, stepUpOptions, stepUpVerify,
refreshSession, signOut, updateMe, renameMyPasskey, removeMyPasskey, revokeMySession,
inviteMember, updateMember, revokeMemberSessions, reissueEnrolment,
resendInvitation, revokeInvitation, createRole, updateRole, retireRole, createApiKey,
revokeApiKey, markVisit, createAgentAccessKey, createMyToken, revokeMyToken, switchContext,
acceptInvitation.

The ceremonies run for real against py_webauthn through the software authenticator in
tests_webauthn_support.py; the emailed link and code are read from the mock mailer.

Prefixes hosted: ACC, ID.
"""

from __future__ import annotations

import ast
import hashlib
import re
import secrets
from datetime import UTC, datetime, timedelta
from pathlib import Path
from typing import Any
from io import StringIO
from unittest import mock, skip

from django.conf import settings
from django.core.management import call_command
from django.core.cache import cache
from django.db import DatabaseError, connection, transaction
from django.test import RequestFactory, override_settings
from django.utils import timezone

from apps.identity import api_keys_logic, invitation_logic, roles_logic, session_logic, tokens
from apps.identity.models import (
    ApiKey,
    Invitation,
    InvitationKind,
    LoginEvent,
    LoginEventKind,
    LoginMethod,
    Membership,
    OtpCode,
    PlatformRole,
    PlatformRoleAssignment,
    TenantRole,
    User,
    UserSession,
    UserStatus,
    WebAuthnCredential,
)
from apps.identity.tests_webauthn_support import SoftwareAuthenticator
from apps.library.seeds import seed_languages
from apps.shared import factories, permissions as perms, tenancy
from apps.shared.adapters.mailer import MockMailer
from apps.shared.authentication import ApiKeyAuth
from apps.shared.models import AuditEvent
from apps.shared.routes import iter_operations
from apps.shared.testing import ScenarioTestCase, sign_in
from config.api import api
from apps.shared.permissions import gate_of
from apps.shared.testing import b64url_decode

ANNA = "anna@bank.example"
CHROME_ON_WINDOWS = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36"
LINK = re.compile(r"/invite#(\S+)")
CODE = re.compile(r"Your code is (\d+)")
COOKIE = session_logic.refresh_cookie_name()
# The library bookmark of ID-S32 starts here, months before any test runs: the move is
# proven by the stamp leaving this anchor, never by comparing it with today (CLAUDE.md §11).
SEEN_BEFORE = datetime(2026, 6, 1, 9, 0, tzinfo=UTC)

# Every non-GET route an API key's scope reaches, frozen so that none lands unreviewed
# (ID-10, AC-PRO1). ID-S21 asserts the registered scope-gated set equals this one, so a new
# agent-writable route fails the scenario until someone adds its line and says here why a
# key may make that call. None of them touches a library record: the library's only door is
# a proposal, and what each route does behind its scope is its own app's scenario.
AGENT_WRITABLE_ROUTES: frozenset[tuple[str, str, str]] = frozenset(
    {
        ("POST", "/agent-runs", perms.SCOPE_AGENT_RUNS_WRITE),  # an agent opens its own run (AGT-01)
        ("PATCH", "/agent-runs/{run_id}", perms.SCOPE_AGENT_RUNS_WRITE),  # and closes it (AGT-01)
        ("POST", "/agent-runs/{run_id}/source-checks", perms.SCOPE_SOURCES_WRITE),  # what the run checked (WAT-01)
        ("POST", "/changes/{change_id}/documents", perms.SCOPE_CHANGES_WRITE),  # a page it screened (AGT-07)
        ("POST", "/search/similar", perms.SCOPE_SEARCH_READ),  # a read over POST: what already exists (AGT-02)
        # a read over POST: what applies to what a bank's own agent builds (ACC-06, acc-what-applies)
        ("POST", "/agent-access/what-applies", perms.SCOPE_LIBRARY_READ),
    }
)


def _find(pattern: re.Pattern[str], text: str) -> str:
    match = pattern.search(text)
    assert match is not None, f"{pattern.pattern!r} not found in the mail body"
    return match.group(1)


class IdentityScenarioTests(ScenarioTestCase):
    """Scenario tests for apps.identity, one method per @integration scenario."""

    def setUp(self) -> None:
        MockMailer.reset()
        cache.clear()
        seed_languages()
        self.tenant = factories.tenant(slug="bank")
        self.admin = factories.member(
            self.tenant, roles=("admin",), user_row=factories.user(email="erik@bank.example", name="Erik Holm")
        ).user
        self.second_admin = factories.member(
            self.tenant, roles=("admin",), user_row=factories.user(email="maria@bank.example", name="Maria Ek")
        ).user

    # --- helpers --------------------------------------------------------------------------
    def _bearer(self, token: str) -> dict[str, Any]:
        return {"HTTP_AUTHORIZATION": f"Bearer {token}"}

    def _cookie(self, value: str) -> dict[str, Any]:
        return {"HTTP_COOKIE": f"{COOKIE}={value}"}

    def _post(self, path: str, body: dict[str, Any] | None = None, **extra: Any) -> Any:  # compliance: allow-kwargs test helper forwarding request headers
        return self.client.post(f"/api/v1{path}", data=body or {}, content_type="application/json", **extra)

    def _invite(self, email: str = ANNA, roles: tuple[str, ...] = ("compliance_officer", "reader")) -> tuple[Invitation, str]:
        response = self._post("/tenant/members", {"email": email, "roleKeys": list(roles)}, **sign_in(self.admin, tenant=self.tenant, step_up=True))
        self.assertEqual(response.status_code, 201, response.content)
        token = _find(LINK, MockMailer.sent[-1].body)
        self.activate(self.tenant)
        return Invitation.objects.get(pk=response.json()["id"]), token

    def _open_and_get_code(self, token: str) -> str:
        response = self._post("/auth/invitations/open", {"token": token})
        self.assertEqual(response.status_code, 202, response.content)
        return _find(CODE, MockMailer.sent[-1].body)

    def _verify_code(self, email: str, code: str) -> Any:
        return self._post("/auth/code/verify", {"email": email, "code": code})

    def _verify_invitation(self, token: str, code: str) -> Any:
        return self._post("/auth/invitations/verify", {"token": token, "code": code})

    def _register(self, access_token: str, authenticator: SoftwareAuthenticator, nickname: str | None = None) -> Any:
        """The screen sends no nickname (the server names the passkey from the device); a
        nickname is still accepted when given."""
        options = self._post("/auth/passkeys/register/options", **self._bearer(access_token))
        self.assertEqual(options.status_code, 200, options.content)
        body: dict[str, Any] = {"credential": authenticator.register(options.json())}
        if nickname is not None:
            body["nickname"] = nickname
        return self._post("/auth/passkeys/register/verify", body, HTTP_USER_AGENT=CHROME_ON_WINDOWS, **self._bearer(access_token))

    def _enrol(self, email: str = ANNA, nickname: str | None = None) -> tuple[User, SoftwareAuthenticator, dict[str, Any], str]:
        """Invite, open the link, verify the code, register the first passkey. Returns the
        user, the authenticator, the enrolment-complete response body and the refresh cookie."""
        _, token = self._invite(email)
        code = self._open_and_get_code(token)
        verified = self._verify_code(email, code)
        self.assertEqual(verified.status_code, 200, verified.content)
        authenticator = SoftwareAuthenticator()
        registered = self._register(verified.json()["accessToken"], authenticator, nickname)
        self.assertEqual(registered.status_code, 201, registered.content)
        return User.objects.get(email=email), authenticator, registered.json(), registered.cookies[COOKIE].value

    def _sign_in(self, authenticator: SoftwareAuthenticator) -> Any:
        options = self._post("/auth/passkeys/authenticate/options")
        self.assertEqual(options.status_code, 200, options.content)
        return self._post("/auth/passkeys/authenticate/verify", {"credential": authenticator.assert_(options.json())})

    def _step_up(self, access_token: str, authenticator: SoftwareAuthenticator) -> Any:
        options = self._post("/auth/step-up/options", **self._bearer(access_token))
        self.assertEqual(options.status_code, 200, options.content)
        return self._post("/auth/step-up/verify", {"credential": authenticator.assert_(options.json())}, **self._bearer(access_token))

    def _admin_with_passkey(self, user: User) -> SoftwareAuthenticator:
        """A software authenticator whose key is the user's stored passkey, so the real
        step-up ceremony verifies."""
        authenticator = SoftwareAuthenticator()
        authenticator.user_handle = user.id.bytes
        factories.passkey(user, public_key=tokens.b64url(authenticator.cose_public_key()), credential_id=authenticator.credential_id_b64)
        return authenticator

    def _later(self, **delta: int) -> Any:  # compliance: allow-kwargs test helper forwarding timedelta fields
        return mock.patch.object(timezone, "now", return_value=timezone.now() + timedelta(**delta))

    # --- scenarios ------------------------------------------------------------------------
    def test_id_s1(self) -> None:
        """ID-S1

        An invitation carries roles and a single-use token that expires (ID-01).
        """
        invitation, token = self._invite()
        self.assertEqual(invitation.kind, InvitationKind.INVITE.value)
        self.assertEqual(sorted(invitation.role_links.values_list("role__key", flat=True)), ["compliance_officer", "reader"])
        self.assertEqual(invitation.token_hash, hashlib.sha256(token.encode()).hexdigest())
        self.assertNotEqual(invitation.token_hash, token)
        self.assertEqual(len(MockMailer.sent), 1, "the plain token appears only in the emailed link")
        self.assertEqual(MockMailer.sent[0].to, ANNA)
        self.assertNotIn(token, str(AuditEvent.objects.filter(subject_id=invitation.id).values()))
        # Expired: opening after INVITATION_TTL_HOURS (a setting) answers 410.
        with self._later(hours=settings.INVITATION_TTL_HOURS + 1):
            expired = self._post("/auth/invitations/open", {"token": token})
        self.assertEqual(expired.status_code, 410)
        self.assertEqual(expired.json()["code"], "invitation_expired")
        # Consumed: after enrolment the same link answers 410 too.
        user, authenticator, body, _ = self._enrol("bo@bank.example")
        self.activate(self.tenant)
        consumed_token = _find(LINK, next(m.body for m in MockMailer.sent if m.to == "bo@bank.example" and "/invite#" in m.body))
        consumed = self._post("/auth/invitations/open", {"token": consumed_token})
        self.assertEqual(consumed.status_code, 410)
        self.assertEqual(consumed.json()["code"], "invitation_expired")
        # An unknown token is 410 as well: the answer never says which.
        self.assertEqual(self._post("/auth/invitations/open", {"token": "not-a-token"}).status_code, 410)

    def test_id_s2(self) -> None:
        """ID-S2

        Opening the invitation sends a six-digit code within its limits (ID-02).
        """
        _, token = self._invite()
        sent_before = len(MockMailer.sent)
        code = self._open_and_get_code(token)
        self.assertEqual(len(MockMailer.sent), sent_before + 1, "exactly one code mail")
        self.assertEqual(MockMailer.sent[-1].to, ANNA)
        self.assertEqual(len(code), settings.ENROLMENT_CODE_DIGITS)
        self.assertTrue(code.isdigit())
        row = OtpCode.objects.get(email=ANNA, consumed_at__isnull=True)
        self.assertNotEqual(row.code_hash, code)
        self.assertEqual(row.code_hash, tokens.hash_code(code, row.salt))
        self.assertEqual(row.max_attempts, settings.ENROLMENT_CODE_MAX_ATTEMPTS)
        self.assertAlmostEqual(
            row.expires_at, row.created_at + timedelta(minutes=settings.ENROLMENT_CODE_TTL_MINUTES), delta=timedelta(seconds=5)
        )
        # The link's token and the code alone verify; no email address travels. A code
        # issued for another address is refused with this token.
        _, other_token = self._invite("bo@bank.example")
        other_code = self._open_and_get_code(other_token)
        if other_code != code:
            refused = self._verify_invitation(token, other_code)
            self.assertEqual((refused.status_code, refused.json()["code"]), (400, "invalid_code"))
        verified = self._verify_invitation(token, code)
        self.assertEqual(verified.status_code, 200, verified.content)
        self.assertEqual(verified.json()["sessionKind"], "enrolment")
        # The limit per address (a setting) fires on the request after it, with the
        # rate limiter switched on for this one proof (config/test_settings.py override 6).
        with override_settings(RATE_LIMITING_ENABLED=True, E2E_MODE=False):
            cache.clear()
            for _ in range(settings.ENROLMENT_CODE_RATE_PER_ADDRESS_PER_HOUR):
                self.assertEqual(self._post("/auth/code/request", {"email": ANNA}).status_code, 202)
            limited = self._post("/auth/code/request", {"email": ANNA})
        self.assertEqual(limited.status_code, 429)
        self.assertEqual(limited.json()["code"], "rate_limited")

    def test_id_s3(self) -> None:
        """ID-S3

        A wrong code is refused and locks after five attempts (ID-02).
        """
        _, token = self._invite()
        code = self._open_and_get_code(token)
        wrong = "000000" if code != "000000" else "111111"
        with mock.patch.object(tokens.secrets, "compare_digest", wraps=secrets.compare_digest) as compare:
            for attempt in range(settings.ENROLMENT_CODE_MAX_ATTEMPTS):
                response = self._verify_code(ANNA, wrong)
                self.assertEqual(response.status_code, 400, f"attempt {attempt + 1}")
                self.assertEqual(response.json()["code"], "invalid_code")
            self.assertEqual(compare.call_count, settings.ENROLMENT_CODE_MAX_ATTEMPTS, "every attempt compares in constant time")
        locked = self._verify_code(ANNA, code)
        self.assertEqual(locked.status_code, 400)
        self.assertEqual(locked.json()["code"], "code_locked")
        events = LoginEvent.objects.filter(email=ANNA, method=LoginMethod.EMAIL_CODE.value, success=False)
        self.assertGreaterEqual(events.filter(event=LoginEventKind.CODE_FAILED.value).count(), settings.ENROLMENT_CODE_MAX_ATTEMPTS - 1)
        self.assertGreaterEqual(events.filter(event=LoginEventKind.CODE_LOCKED.value).count(), 1)

    def test_id_s4(self) -> None:
        """ID-S4

        The enrolment session reaches only passkey registration and GET /me (ID-02, AC-ID2).
        """
        _, token = self._invite()
        code = self._open_and_get_code(token)
        verified = self._verify_code(ANNA, code)
        self.assertEqual(verified.status_code, 200)
        self.assertEqual(verified.json()["sessionKind"], "enrolment")
        enrolment_token = verified.json()["accessToken"]
        me = self.client.get("/api/v1/me", **self._bearer(enrolment_token))
        self.assertEqual(me.status_code, 200)
        self.assertTrue(me.json()["enrolmentPending"])
        for path in ("/tenant", "/tenant/roles", "/tenant/members", "/me/passkeys", "/me/sessions"):
            with self.subTest(path=path):
                refused = self.client.get(f"/api/v1{path}", **self._bearer(enrolment_token))
                self.assertEqual(refused.status_code, 403)
                self.assertEqual(refused.json()["code"], "enrolment_only")
        registered = self._register(enrolment_token, SoftwareAuthenticator(), "Laptop")
        self.assertEqual(registered.status_code, 201)

    def test_id_s5(self) -> None:
        """ID-S5

        The first passkey activates the account and asks for a second one (ID-02, ID-03).
        """
        user, authenticator, body, _ = self._enrol(nickname=None)
        row = WebAuthnCredential.objects.get(user=user)
        self.assertEqual(row.credential_id, authenticator.credential_id_b64)
        self.assertEqual(b64url_decode(row.public_key), authenticator.cose_public_key())
        self.assertEqual(row.sign_count, 0)
        self.assertEqual(row.transports, ["internal", "hybrid"])
        self.assertEqual(row.aaguid, "00000000-0000-0000-0000-000000000000")
        self.assertTrue(row.backup_eligible)
        self.assertTrue(row.backed_up)
        self.assertEqual(row.device_type, "multi_device")
        # No name was sent: the zero AAGUID names no provider, so the registering browser
        # does (apps/identity/passkey_names.py), and the confirmation shows the same name.
        self.assertEqual(row.nickname, "Chrome on Windows")
        self.assertEqual(body["passkey"]["nickname"], "Chrome on Windows")
        self.assertIsNotNone(row.created_at)
        self.assertIsNotNone(row.last_used_at)
        self.assertEqual(user.status, UserStatus.ACTIVE.value)
        sessions = UserSession.objects.filter(user=user).order_by("created_at")
        self.assertEqual([s.kind for s in sessions], ["enrolment", "full"])
        self.assertIsNotNone(sessions[0].revoked_at, "the enrolment session is replaced")
        self.assertIsNone(sessions[1].revoked_at)
        self.assertEqual(body["sessionKind"], "full")
        self.assertTrue(body["accessToken"])
        self.activate(self.tenant)
        membership = Membership.objects.get(user=user, tenant=self.tenant)
        self.assertEqual(sorted(membership.roles.values_list("key", flat=True)), ["compliance_officer", "reader"])
        me = self.client.get("/api/v1/me", **self._bearer(body["accessToken"]))
        self.assertFalse(me.json()["enrolmentPending"])
        self.assertEqual(me.json()["passkeyCount"], 1, "the screen prompts for a second passkey from this count")
        self.assertTrue(LoginEvent.objects.filter(user=user, event=LoginEventKind.ENROLLED.value, success=True).exists())

    def test_id_s6(self) -> None:
        """ID-S6

        A code request for an enrolled account looks normal and sends nothing (ID-03, AC-ID1).
        """
        user, _, _, _ = self._enrol()
        MockMailer.reset()
        with mock.patch("apps.identity.code_logic.tokens.hash_code", wraps=tokens.hash_code) as hashing:
            enrolled = self._post("/auth/code/request", {"email": ANNA})
            unknown = self._post("/auth/code/request", {"email": "nobody@nowhere.example"})
            self.assertEqual(hashing.call_count, 2, "the same hashing work on both paths")
        self.assertEqual(enrolled.status_code, 202)
        self.assertEqual(unknown.status_code, 202)
        self.assertEqual(enrolled.json(), unknown.json())
        self.assertEqual(enrolled.content, unknown.content)
        self.assertEqual(MockMailer.sent, [], "the mailer sent nothing")
        self.assertTrue(
            LoginEvent.objects.filter(user=user, event=LoginEventKind.CODE_REFUSED_ENROLLED.value, success=False).exists()
        )
        # And the code path is closed for good: even a code that exists is refused.
        self.assertEqual(self._verify_code(ANNA, "123456").json()["code"], "invalid_code")

    def test_id_s7(self) -> None:
        """ID-S7

        No password exists anywhere (ID-03).
        """
        from django.apps import apps as django_apps

        for model in django_apps.get_models():
            for field in model._meta.get_fields():
                self.assertNotIn("password", field.name.lower(), f"{model._meta.label}.{field.name}")
        self.assertFalse(hasattr(User, "password"))
        self.assertFalse(hasattr(User, "set_password"))
        schema = api.get_openapi_schema(path_prefix="/api/v1")
        for name, component in schema["components"]["schemas"].items():
            self.assertNotIn("password", " ".join(component.get("properties", {})).lower(), name)
        self.assertEqual(settings.AUTHENTICATION_BACKENDS, [])
        self.assertEqual(settings.AUTH_PASSWORD_VALIDATORS, [])

    def test_id_s8(self) -> None:
        """ID-S8

        Passkey sign-in issues a session (ID-03).
        """
        user, authenticator, _, _ = self._enrol()
        response = self._sign_in(authenticator)
        self.assertEqual(response.status_code, 200, response.content)
        body = response.json()
        self.assertTrue(body["accessToken"])
        self.assertEqual(body["sessionKind"], "full")
        self.assertEqual(body["expiresIn"], settings.ACCESS_TOKEN_TTL_MINUTES * 60)
        cookie = response.cookies[COOKIE]
        self.assertTrue(cookie["httponly"])
        self.assertTrue(cookie["secure"])
        self.assertEqual(cookie["samesite"], "Strict")
        self.assertEqual(cookie["path"], settings.REFRESH_COOKIE_PATH)
        session = UserSession.objects.filter(user=user, kind="full", revoked_at__isnull=True).order_by("-created_at").first()
        assert session is not None
        self.assertEqual(session.refresh_token_hash, tokens.hash_token(cookie.value.split(".", 1)[1]))
        self.assertEqual(session.tenant_id, self.tenant.id)
        self.assertTrue(LoginEvent.objects.filter(user=user, event=LoginEventKind.SIGNIN.value, method=LoginMethod.PASSKEY.value, success=True).exists())
        self.assertEqual(WebAuthnCredential.objects.get(user=user).sign_count, 1)
        # A wrong key is refused and logged.
        options = self._post("/auth/passkeys/authenticate/options")
        failed = self._post("/auth/passkeys/authenticate/verify", {"credential": authenticator.assert_(options.json(), wrong_key=True)})
        self.assertEqual(failed.status_code, 401)
        self.assertEqual(failed.json()["code"], "signin_failed")
        self.assertTrue(LoginEvent.objects.filter(user=user, event=LoginEventKind.SIGNIN_FAILED.value).exists())

    def test_id_s9(self) -> None:
        """ID-S9

        Refresh rotates and a replayed refresh is refused after the grace window (ID-03).
        """
        user, _, _, first = self._enrol()
        refreshed = self._post("/auth/refresh", **self._cookie(first))
        self.assertEqual(refreshed.status_code, 200, refreshed.content)
        second = refreshed.cookies[COOKIE].value
        self.assertNotEqual(second, first, "a new refresh token is issued and the old one retired")
        session = UserSession.objects.get(user=user, kind="full")
        self.assertEqual(session.refresh_token_hash, tokens.hash_token(second.split(".", 1)[1]))
        self.assertEqual(session.previous_refresh_hash, tokens.hash_token(first.split(".", 1)[1]))
        # Inside the grace window (a setting): the old token still answers, no third token.
        replay = self._post("/auth/refresh", **self._cookie(first))
        self.assertEqual(replay.status_code, 200)
        self.assertNotIn(COOKIE, replay.cookies)
        self.assertTrue(replay.json()["accessToken"])
        # After the grace window: 401 and the whole session is revoked.
        with self._later(seconds=settings.REFRESH_REPLAY_GRACE_SECONDS + 1):
            late = self._post("/auth/refresh", **self._cookie(first))
        self.assertEqual(late.status_code, 401)
        session.refresh_from_db()
        self.assertIsNotNone(session.revoked_at)
        self.assertEqual(session.revoked_reason, "refresh_replay")
        self.assertTrue(LoginEvent.objects.filter(user=user, event=LoginEventKind.REFRESH_REPLAY.value).exists())
        self.assertEqual(self._post("/auth/refresh", **self._cookie(second)).status_code, 401, "the current token died with the session")

    def test_id_s10(self) -> None:
        """ID-S10

        A user adds and renames passkeys and can never remove the last one (ID-04).
        """
        user, _, body, _ = self._enrol()
        headers = self._bearer(body["accessToken"])
        # An enrolment mints no step-up assertion (F9 narrowed, ID-S14), but the new
        # session is younger than the window, so the second-passkey prompt needs none.
        self.assertIsNone(self.client.get("/api/v1/me", **headers).json()["stepUpValidUntil"])
        added = self._register(body["accessToken"], SoftwareAuthenticator())
        self.assertEqual(added.status_code, 201, added.content)
        self.assertIsNone(added.json()["accessToken"], "adding a passkey to a full session issues no new session")
        listed = self.client.get("/api/v1/me/passkeys", **headers).json()
        # Named from the same browser, so the second one carries a counter.
        self.assertEqual([p["nickname"] for p in listed], ["Chrome on Windows", "Chrome on Windows (2)"])
        for passkey in listed:
            self.assertIn("createdAt", passkey)
            self.assertIn("lastUsedAt", passkey)
        laptop, phone = listed
        renamed = self.client.patch(f"/api/v1/me/passkeys/{phone['id']}", data={"nickname": "Work phone"}, content_type="application/json", **headers)
        self.assertEqual(renamed.status_code, 200)
        self.assertEqual(renamed.json()["nickname"], "Work phone")
        self.assertEqual({k: v for k, v in renamed.json().items() if k != "nickname"}, {k: v for k, v in phone.items() if k != "nickname"})
        removed = self.client.delete(f"/api/v1/me/passkeys/{laptop['id']}", **headers)
        self.assertEqual(removed.status_code, 204)
        self.assertEqual([p["id"] for p in self.client.get("/api/v1/me/passkeys", **headers).json()], [phone["id"]])
        last = self.client.delete(f"/api/v1/me/passkeys/{phone['id']}", **headers)
        self.assertEqual(last.status_code, 409)
        self.assertEqual(last.json()["code"], "last_passkey")
        self.assertEqual(WebAuthnCredential.objects.filter(user=user, retired_at__isnull=True).count(), 1)
        # Outside the step-up window, adding or removing a passkey asks for a fresh assertion (F9).
        with self._later(minutes=settings.STEP_UP_FRESHNESS_MINUTES + 1):
            stale_add = self._post("/auth/passkeys/register/options", **headers)
            self.assertEqual(stale_add.status_code, 200)
            stale_verify = self._post(
                "/auth/passkeys/register/verify",
                {"credential": SoftwareAuthenticator().register(stale_add.json()), "nickname": "Late"},
                **headers,
            )
            stale_delete = self.client.delete(f"/api/v1/me/passkeys/{phone['id']}", **headers)
        self.assertEqual((stale_verify.status_code, stale_verify.json()["code"]), (403, "step_up_required"))
        self.assertEqual((stale_delete.status_code, stale_delete.json()["code"]), (403, "step_up_required"))

    def test_id_s11(self) -> None:
        """ID-S11

        A user sees and revokes their sessions (ID-04).
        """
        user, authenticator, body, _ = self._enrol()
        other = self._sign_in(authenticator)
        self.assertEqual(other.status_code, 200)
        other_cookie = other.cookies[COOKIE].value
        headers = self._bearer(body["accessToken"])
        listed = self.client.get("/api/v1/me/sessions", **headers).json()
        self.assertEqual(len(listed), 2)
        self.assertEqual(sum(1 for s in listed if s["current"]), 1)
        for session in listed:
            self.assertIn("createdAt", session)
            self.assertIn("lastSeenAt", session)
            self.assertIn("userAgent", session)
        other_id = next(s["id"] for s in listed if not s["current"])
        revoked = self.client.delete(f"/api/v1/me/sessions/{other_id}", **headers)
        self.assertEqual(revoked.status_code, 204)
        self.assertEqual(self._post("/auth/refresh", **self._cookie(other_cookie)).status_code, 401)
        self.assertEqual(len(self.client.get("/api/v1/me/sessions", **headers).json()), 1)

    def test_id_s12(self) -> None:
        """ID-S12

        A tenant admin re-issues enrolment behind step-up (ID-05).
        """
        user, authenticator, body, _ = self._enrol()
        self._sign_in(authenticator)
        MockMailer.reset()
        headers = sign_in(self.admin, tenant=self.tenant, step_up=True)
        response = self._post(f"/tenant/members/{user.id}/reissue-enrolment", **headers)
        self.assertEqual(response.status_code, 202, response.content)
        self.assertEqual(response.json(), {})
        self.assertFalse(UserSession.objects.filter(user=user, revoked_at__isnull=True).exists(), "every session revoked")
        self.assertFalse(WebAuthnCredential.objects.filter(user=user, retired_at__isnull=True).exists(), "every passkey retired")
        user.refresh_from_db()
        self.assertEqual(user.status, UserStatus.INVITED.value, "she is awaiting enrolment again")
        self.activate(self.tenant)
        invitation = Invitation.objects.get(email=ANNA, accepted_at__isnull=True, revoked_at__isnull=True)
        self.assertEqual(invitation.kind, InvitationKind.REENROLMENT.value)
        recipients = sorted(m.to for m in MockMailer.sent)
        self.assertEqual(recipients, [ANNA, "maria@bank.example"], "the user and the other admin are notified")
        event = AuditEvent.objects.get(action="member.enrolment_reissued", subject_id=user.id)
        self.assertEqual(event.actor_id, self.admin.id)
        self.assertIsNotNone(event.step_up_assertion_id)
        self.assertTrue(LoginEvent.objects.filter(user=user, event=LoginEventKind.REENROLMENT_ISSUED.value).exists())
        # The code path is open again for the address, and the old passkey no longer signs in.
        self.assertEqual(self._post("/auth/code/request", {"email": ANNA}).status_code, 202)
        self.assertEqual(MockMailer.sent[-1].to, ANNA)
        self.assertIn("Your code is", MockMailer.sent[-1].body)
        self.assertEqual(self._sign_in(authenticator).status_code, 401)

    def test_id_s13(self) -> None:
        """ID-S13

        The last admin recovers through platform support (ID-05).
        """
        from apps.tenants.models import SupportAccess

        lonely = factories.tenant(slug="lonely")
        only_admin = factories.member(lonely, roles=("admin",), user_row=factories.user(email="sole@lonely.example")).user
        factories.passkey(only_admin)
        support = factories.platform_user(roles=("platform_admin",), email="support@bleqq.test")
        headers = sign_in(support, tenant=None, step_up=True)
        body = {"reason": "Lost every passkey", "ticketRef": "SUP-42", "outOfBandCheck": "Called back on the registered number"}
        response = self._post(f"/console/tenants/{lonely.id}/members/{only_admin.id}/reissue-enrolment", body, **headers)
        self.assertEqual(response.status_code, 202, response.content)
        self.activate(lonely)
        access = SupportAccess.objects.get(tenant=lonely)
        self.assertEqual(access.platform_user_id, support.id)
        self.assertEqual((access.reason, access.ticket_ref, access.access_level), ("Lost every passkey", "SUP-42", "write"))
        self.assertIsNotNone(access.ended_at, "one-shot: the grant closes with the action")
        recorded = AuditEvent.objects.get(action="support_access.recorded", subject_id=access.id)
        self.assertEqual(recorded.after["outOfBandCheck"], "Called back on the registered number")
        self.assertIsNotNone(recorded.step_up_assertion_id)
        reissued = AuditEvent.objects.get(action="member.enrolment_reissued", subject_id=only_admin.id)
        self.assertEqual(reissued.after["supportAccessId"], str(access.id))
        invitation = Invitation.objects.get(email="sole@lonely.example", accepted_at__isnull=True, revoked_at__isnull=True)
        self.assertEqual(invitation.kind, InvitationKind.REENROLMENT.value)
        self.assertFalse(WebAuthnCredential.objects.filter(user=only_admin, retired_at__isnull=True).exists())
        # The re-issued enrolment runs the same ceremony (which prompts for a second passkey).
        token = _find(LINK, next(m.body for m in MockMailer.sent if m.to == "sole@lonely.example"))
        code = self._open_and_get_code(token)
        self.assertEqual(self._verify_code("sole@lonely.example", code).json()["sessionKind"], "enrolment")
        # Another tenant's id, or one that does not exist, is a 404.
        missing = self._post(f"/console/tenants/00000000-0000-4000-8000-0000000000ff/members/{only_admin.id}/reissue-enrolment", body, **headers)
        self.assertEqual(missing.status_code, 404)

    def test_id_s14(self) -> None:
        """ID-S14

        A sensitive action without a fresh assertion answers step_up_required (ID-06, AC-ID3).
        """
        user, _, _, _ = self._enrol()
        no_step_up = sign_in(self.admin, tenant=self.tenant)
        response = self._post(f"/tenant/members/{user.id}/reissue-enrolment", **no_step_up)
        self.assertEqual(response.status_code, 403)
        self.assertEqual(response.json()["code"], "step_up_required")
        self.assertIn("detail", response.json())
        # An assertion older than the window (a setting) is stale too.
        stale = sign_in(self.admin, tenant=self.tenant, step_up=True)
        with self._later(minutes=settings.STEP_UP_FRESHNESS_MINUTES + 1):
            late = self._post(f"/tenant/members/{user.id}/reissue-enrolment", **stale)
        self.assertEqual(late.status_code, 403)
        self.assertEqual(late.json()["code"], "step_up_required")
        self.assertTrue(WebAuthnCredential.objects.filter(user=user, retired_at__isnull=True).exists(), "nothing happened")

    def test_id_s15(self) -> None:
        """ID-S15

        A completed sensitive action references its assertion on the audit event (ID-06, AC-ID3).
        """
        user, _, _, _ = self._enrol()
        authenticator = self._admin_with_passkey(self.admin)
        headers = sign_in(self.admin, tenant=self.tenant)
        stepped = self._step_up(headers["HTTP_AUTHORIZATION"].split(" ", 1)[1], authenticator)
        self.assertEqual(stepped.status_code, 200, stepped.content)
        assertion_id = stepped.json()["assertionId"]
        self.assertIn("expiresAt", stepped.json())
        me = self.client.get("/api/v1/me", **headers).json()
        self.assertIsNotNone(me["stepUpValidUntil"])
        response = self._post(f"/tenant/members/{user.id}/reissue-enrolment", **headers)
        self.assertEqual(response.status_code, 202, response.content)
        self.activate(self.tenant)
        event = AuditEvent.objects.get(action="member.enrolment_reissued", subject_id=user.id)
        self.assertEqual(str(event.step_up_assertion_id), assertion_id)
        self.assertTrue(LoginEvent.objects.filter(user=self.admin, event=LoginEventKind.STEP_UP.value, success=True).exists())
        # A wrong key fails the step-up and is logged.
        options = self._post("/auth/step-up/options", **headers)
        failed = self._post("/auth/step-up/verify", {"credential": authenticator.assert_(options.json(), wrong_key=True)}, **headers)
        self.assertEqual(failed.status_code, 400)
        self.assertEqual(failed.json()["code"], "step_up_failed")

    @skip("pending: ID-S16 (ID-07, chunk 11)")
    def test_id_s16(self) -> None:
        """ID-S16

        A tenant can require attested device-bound authenticators (ID-07).
        """

    def test_id_s17(self) -> None:
        """ID-S17

        Session limits are tenant policy within platform maximums (ID-08).
        """
        from apps.tenants.models import SecurityPolicy

        self.activate(self.tenant)
        SecurityPolicy.objects.create(tenant=self.tenant, session_idle_minutes=15, session_absolute_hours=8)
        cookie = sign_in(self.admin, tenant=self.tenant)["HTTP_COOKIE"]
        refreshed = self._post("/auth/refresh", HTTP_COOKIE=cookie)
        self.assertEqual(refreshed.status_code, 200, refreshed.content)
        self.assertAlmostEqual(int(refreshed.cookies[COOKIE]["max-age"]), 8 * 3600, delta=5)
        with self._later(minutes=16):
            idle = self._post("/auth/refresh", **self._cookie(refreshed.cookies[COOKIE].value))
        self.assertEqual(idle.status_code, 401)
        self.assertEqual(idle.json()["code"], "unauthenticated")
        self.activate(self.tenant)
        self.assertEqual(UserSession.objects.get(user=self.admin, tenant=self.tenant).revoked_reason, "idle")
        # An admin's write above the platform maximum (a setting) is refused (putSecurityPolicy).
        above = self.client.put(
            "/api/v1/tenant/security-policy",
            data={"sessionIdleMinutes": 15, "sessionAbsoluteHours": settings.SESSION_ABSOLUTE_HOURS_MAX + 1},
            content_type="application/json",
            **sign_in(self.admin, tenant=self.tenant, step_up=True),
        )
        self.assertEqual((above.status_code, above.json()["code"]), (422, "above_platform_maximum"))
        self.activate(self.tenant)
        self.assertEqual(SecurityPolicy.objects.get(tenant=self.tenant).session_absolute_hours, 8)

    def test_id_s18(self) -> None:
        """ID-S18

        Permissions are code and roles are rows (ID-09).
        """
        headers = sign_in(self.admin, tenant=self.tenant, step_up=True)
        seeded = self.client.get("/api/v1/tenant/roles", **headers).json()
        self.assertEqual([r["key"] for r in seeded], list(k for k in perms.SYSTEM_ROLES if k not in ("library_editor", "platform_admin")))
        self.assertTrue(all(r["isSystem"] for r in seeded))
        body = {
            "key": "legal_reviewer",
            "labels": {"en": "Legal reviewer", "sv": "Juridisk granskare"},
            "usageNote": "Reads cases and adds input; never triages.",
            "permissions": [perms.CASES_READ, perms.CASES_CONTRIBUTE],
        }
        created = self._post("/tenant/roles", body, **headers)
        self.assertEqual(created.status_code, 201, created.content)
        self.assertEqual(created.json()["label"], "Legal reviewer")
        self.activate(self.tenant)
        row = TenantRole.objects.get(tenant=self.tenant, key="legal_reviewer")
        self.assertEqual(sorted(row.permissions), sorted([perms.CASES_CONTRIBUTE, perms.CASES_READ]))
        self.assertFalse(row.is_system)
        reviewer = factories.member(self.tenant, roles=("legal_reviewer",)).user
        me = self.client.get("/api/v1/me", **sign_in(reviewer, tenant=self.tenant)).json()
        self.assertIn(perms.CASES_CONTRIBUTE, me["permissions"])
        self.assertNotIn(perms.CASES_TRIAGE, me["permissions"])
        self.assertEqual([r["label"] for r in me["roles"]], ["Legal reviewer"])
        denied = self.client.get("/api/v1/tenant/members", **sign_in(reviewer, tenant=self.tenant))
        self.assertEqual(denied.status_code, 403)
        # A permission change on a role needs step-up; a relabel does not.
        plain = sign_in(self.admin, tenant=self.tenant)
        relabel = self.client.patch("/api/v1/tenant/roles/legal_reviewer", data={"labels": {"en": "Legal review"}}, content_type="application/json", **plain)
        self.assertEqual(relabel.status_code, 200, relabel.content)
        self.assertEqual(relabel.json()["label"], "Legal review")
        widen = self.client.patch("/api/v1/tenant/roles/legal_reviewer", data={"permissions": [perms.CASES_TRIAGE]}, content_type="application/json", **plain)
        self.assertEqual(widen.status_code, 403)
        self.assertEqual(widen.json()["code"], "step_up_required")
        unknown = self._post("/tenant/roles", {**body, "key": "x", "permissions": ["not.a.permission"]}, **headers)
        self.assertEqual(unknown.status_code, 422)
        self.assertEqual(unknown.json()["code"], "unknown_key")
        system = self.client.patch("/api/v1/tenant/roles/reader", data={"permissions": [perms.CASES_TRIAGE]}, content_type="application/json", **headers)
        self.assertEqual(system.json()["code"], "system_role")
        in_use = self._post("/tenant/roles/legal_reviewer/retire", **headers)
        self.assertEqual(in_use.status_code, 409)
        self.assertEqual(in_use.json()["code"], "role_in_use")
        # No endpoint or logic compares a role name: the system keys appear as string
        # constants in no api.py or logic module.
        apps_dir = Path(__file__).resolve().parent.parent
        role_keys = {k for k in perms.SYSTEM_ROLES}
        offenders: list[str] = []
        for path in sorted(apps_dir.rglob("*.py")):
            rel = path.relative_to(apps_dir).as_posix()
            if not (rel.endswith("/api.py") or rel.endswith("logic.py")) or rel.endswith("roles_logic.py"):
                continue
            for node in ast.walk(ast.parse(path.read_text(encoding="utf-8"))):
                if isinstance(node, ast.Constant) and isinstance(node.value, str) and node.value in role_keys:
                    offenders.append(f"apps/{rel}:{node.lineno} {node.value!r}")
        self.assertEqual(offenders, [], "an endpoint or logic module compares a role name")

    def test_id_s19(self) -> None:
        """ID-S19

        A tenant always keeps one admin (ID-09).
        """
        lonely = factories.tenant(slug="one-admin")
        only_admin = factories.member(lonely, roles=("admin",)).user
        factories.member(lonely, roles=("reader",))
        headers = sign_in(only_admin, tenant=lonely, step_up=True)
        demoted = self.client.patch(f"/api/v1/tenant/members/{only_admin.id}", data={"roleKeys": ["reader"]}, content_type="application/json", **headers)
        self.assertEqual(demoted.status_code, 409)
        self.assertEqual(demoted.json()["code"], "last_admin")
        removed = self.client.post(f"/api/v1/tenant/members/{only_admin.id}/remove", data={}, content_type="application/json", **headers)
        self.assertEqual(removed.status_code, 409)
        self.assertEqual(removed.json()["code"], "last_admin")
        self.activate(lonely)
        self.assertEqual(sorted(Membership.objects.get(user=only_admin, tenant=lonely).roles.values_list("key", flat=True)), ["admin"])
        # With a second admin the same changes go through, and a title change needs no step-up.
        factories.member(lonely, roles=("admin",))
        plain = sign_in(only_admin, tenant=lonely)
        retitled = self.client.patch(f"/api/v1/tenant/members/{only_admin.id}", data={"title": "Head of compliance"}, content_type="application/json", **plain)
        self.assertEqual(retitled.status_code, 200, retitled.content)
        self.assertEqual(retitled.json()["title"], "Head of compliance")
        demoted = self.client.patch(f"/api/v1/tenant/members/{only_admin.id}", data={"roleKeys": ["reader"]}, content_type="application/json", **headers)
        self.assertEqual(demoted.status_code, 200, demoted.content)
        self.assertEqual([r["key"] for r in demoted.json()["roles"]], ["reader"])

    def test_id_s20(self) -> None:
        """ID-S20

        An API key is shown once, stored hashed and revocable (ID-10).
        Operations: `createApiKey`, `revokeApiKey`, `createAgentKey`, `revokeAgentKey`.
        """
        wanted = [perms.SCOPE_LIBRARY_READ, perms.SCOPE_PROPOSALS_WRITE]
        headers = sign_in(self.admin, tenant=self.tenant, step_up=True)
        created = self._post("/tenant/api-keys", {"name": "Research agent", "scopes": wanted}, **headers)
        self.assertEqual(created.status_code, 201, created.content)
        body = created.json()
        plain = body["plainKey"]
        self.assertTrue(plain.startswith(f"cw_{body['keyPrefix']}_"))
        self.activate(self.tenant)
        row = ApiKey.objects.get(pk=body["id"])
        self.assertEqual(row.key_hash, tokens.hash_token(plain.split("_", 2)[2]))
        self.assertNotIn(plain, str(ApiKey.objects.filter(pk=row.pk).values()))
        self.assertEqual(sorted(row.scopes), sorted(wanted))
        self.assertIsNotNone(row.created_at)
        self.assertIsNone(row.last_used_at)
        listed = self.client.get("/api/v1/tenant/api-keys", **headers).json()
        mine = next(item for item in listed["items"] if item["id"] == str(row.id))
        self.assertNotIn("plainKey", mine)
        self.assertNotIn(plain, created.content.decode().replace(plain, "", 1), "the plain key appears once")
        # Used: the principal carries the scopes, last used updates, the log records it.
        self.assertIsNone(ApiKeyAuth()(RequestFactory().get("/")), "no header, no principal")
        principal = api_keys_logic.resolve_api_key(plain)
        assert principal is not None
        self.assertEqual(principal.tenant_id, self.tenant.id)
        self.assertEqual(principal.scopes, frozenset(wanted))
        row.refresh_from_db()
        self.assertIsNotNone(row.last_used_at)
        self.assertTrue(LoginEvent.objects.filter(api_key=row, event=LoginEventKind.KEY_USED.value).exists())
        self.assertIsNone(api_keys_logic.resolve_api_key(plain[:-1] + ("a" if plain[-1] != "a" else "b")), "a wrong secret")
        # Revoked: the next call answers nothing (401 at the route).
        revoked = self.client.delete(f"/api/v1/tenant/api-keys/{row.id}", **headers)
        self.assertEqual(revoked.status_code, 204)
        self.assertIsNone(api_keys_logic.resolve_api_key(plain))
        self.assertTrue(LoginEvent.objects.filter(api_key=row, event=LoginEventKind.KEY_REVOKED.value).exists())
        # Creating a key without step-up is refused; an unknown scope is a 422, and so is
        # each of the watch writes, which belong to the platform's own agents (D-61).
        self.assertEqual(self._post("/tenant/api-keys", {"name": "x", "scopes": wanted}, **sign_in(self.admin, tenant=self.tenant)).json()["code"], "step_up_required")
        for scope in ("library:write", perms.SCOPE_AGENT_RUNS_WRITE, perms.SCOPE_SOURCES_WRITE, perms.SCOPE_CHANGES_WRITE):
            with self.subTest(scope=scope):
                refused = self._post("/tenant/api-keys", {"name": "x", "scopes": [scope]}, **headers)
                self.assertEqual(refused.status_code, 422, refused.content)
                self.assertEqual(refused.json()["code"], "unknown_key")
                for allowed in perms.TENANT_KEY_SCOPES:
                    self.assertIn(allowed, refused.json()["detail"], "the refusal names what a bank's key may hold")
        # A bank's key that already held a watch write works without it, and the log says so.
        legacy = factories.api_key(self.tenant, scopes=(perms.SCOPE_LIBRARY_READ, perms.SCOPE_CHANGES_WRITE))
        stripped = api_keys_logic.resolve_api_key(legacy.plain_key)
        assert stripped is not None
        self.assertEqual(stripped.scopes, frozenset({perms.SCOPE_LIBRARY_READ}))
        self.activate(self.tenant)
        withheld = LoginEvent.objects.get(api_key=legacy.row, event=LoginEventKind.KEY_SCOPES_WITHHELD.value)
        self.assertEqual((withheld.tenant_id, withheld.success, withheld.failure_reason), (self.tenant.id, False, perms.SCOPE_CHANGES_WRITE))

        # The platform half: a key bound to an agent, minted in the console behind a passkey.
        from apps.agents import testing as agents_testing
        from apps.agents.models import AgentKind
        from apps.identity.models import StepUpAssertion

        tenancy.clear_tenant()
        # A review agent, so its key may hold the review scope: a key's scopes follow its
        # agent's kind (H43, D-93).
        confirmer = agents_testing.agent(kind=AgentKind.REVIEW)
        platform_admin = factories.platform_user(roles=("platform_admin",))
        console = sign_in(platform_admin, step_up=True)
        # The admin picks the agent from the platform's definitions, listed by key.
        definitions = self.client.get("/api/v1/agent-definitions?limit=100", **console)
        self.assertEqual(definitions.status_code, 200, definitions.content)
        listed_keys = [item["key"] for item in definitions.json()["items"]]
        self.assertEqual(listed_keys, sorted(listed_keys))
        picked = next(item for item in definitions.json()["items"] if item["key"] == confirmer.key)
        self.assertEqual((picked["id"], picked["currentVersion"], picked["active"]), (str(confirmer.id), confirmer.current_version, confirmer.active))
        agent_scopes = [perms.SCOPE_AGENT_RUNS_WRITE, perms.SCOPE_LIBRARY_READ, perms.SCOPE_PROPOSALS_REVIEW]
        minted = self._post("/agent-keys", {"name": "Library confirmer, nightly", "agentId": picked["id"], "scopes": agent_scopes}, **console)
        self.assertEqual(minted.status_code, 201, minted.content)
        agent_plain = minted.json()["plainKey"]
        self.assertTrue(agent_plain.startswith(f"cw_{minted.json()['keyPrefix']}_"))
        self.assertNotIn(agent_plain, minted.content.decode().replace(agent_plain, "", 1), "the plain key appears once")
        tenancy.clear_tenant()
        agent_row = ApiKey.objects.get(pk=minted.json()["id"])
        self.assertEqual((agent_row.tenant_id, agent_row.agent_id, agent_row.created_by_id), (None, confirmer.id, platform_admin.id))
        self.assertEqual(agent_row.key_hash, tokens.hash_token(agent_plain.split("_", 2)[2]))
        self.assertEqual(sorted(agent_row.scopes), sorted(agent_scopes))
        audit = AuditEvent.objects.get(action="agent_key.created", subject_id=agent_row.id)
        self.assertIsNone(audit.tenant_id)
        self.assertEqual(audit.step_up_assertion_id, StepUpAssertion.objects.get(session__user=platform_admin).id)
        self.assertNotIn(agent_plain.split("_", 2)[2], str(audit.after) + audit.summary, "the secret is never audited")
        self.assertTrue(LoginEvent.objects.filter(api_key=agent_row, event=LoginEventKind.KEY_CREATED.value, user=platform_admin, tenant__isnull=True).exists())
        on_list = self.client.get("/api/v1/agent-keys", **console).json()["items"]
        listed_key = next(item for item in on_list if item["id"] == str(agent_row.id))
        self.assertNotIn("plainKey", listed_key)
        self.assertEqual(listed_key["agent"]["key"], confirmer.key)
        # Used: it keeps every scope it was given, the review scope included (D-62).
        used = api_keys_logic.resolve_api_key(agent_plain)
        assert used is not None
        self.assertEqual((used.tenant_id, used.agent_id, used.scopes), (None, confirmer.id, frozenset(agent_scopes)))
        self.assertTrue(LoginEvent.objects.filter(api_key=agent_row, event=LoginEventKind.KEY_USED.value, tenant__isnull=True).exists())
        # Revoked: the next call answers 401.
        stopped = self._post(f"/agent-keys/{agent_row.id}/revoke", **console)
        self.assertEqual(stopped.status_code, 200, stopped.content)
        self.assertIsNotNone(stopped.json()["revokedAt"])
        self.assertEqual(self.client.get("/api/v1/proposals", HTTP_X_API_KEY=agent_plain).status_code, 401)
        tenancy.clear_tenant()
        self.assertTrue(LoginEvent.objects.filter(api_key=agent_row, event=LoginEventKind.KEY_REVOKED.value, user=platform_admin).exists())
        self.assertTrue(AuditEvent.objects.filter(action="agent_key.revoked", subject_id=agent_row.id, tenant__isnull=True).exists())
        # Minting one needs the passkey too.
        self.assertEqual(
            self._post("/agent-keys", {"name": "x", "agentId": str(confirmer.id), "scopes": agent_scopes}, **sign_in(platform_admin)).json()["code"],
            "step_up_required",
        )

    def test_id_s21(self) -> None:
        """ID-S21

        No API key scope allows a library edit (ID-10, AC-PRO1).
        """
        from apps.agents import testing as agents_testing

        # Only a platform key bound to an agent can hold every scope that exists; a bank's key
        # holds at most the bank's share of them (D-61, D-62). Both are probed, and the Given
        # is proved rather than assumed: the principal each resolves to holds what it claims.
        tenancy.clear_tenant()
        platform = agents_testing.agent_key(scopes=tuple(sorted(perms.ALL_SCOPES)))
        bank = factories.api_key(self.tenant, scopes=tuple(sorted(perms.TENANT_KEY_SCOPES)))
        # A bank's key bound to no agent access entry holds `tenant:read` to no effect (ACC-04).
        for probe, holds in ((platform, perms.ALL_SCOPES), (bank, perms.TENANT_KEY_SCOPES - {perms.SCOPE_TENANT_READ})):
            resolved = api_keys_logic.resolve_api_key(probe.plain_key)
            assert resolved is not None
            self.assertEqual(resolved.scopes, holds)
        self.assertFalse(any("write" in scope and scope.startswith("library") for scope in perms.ALL_SCOPES))
        self.assertFalse(any(scope.split(":")[0] in {"instruments", "provisions", "obligations"} for scope in perms.ALL_SCOPES))
        library_paths = ("/instruments", "/provisions", "/obligations")
        session_bound = {perms.UngatedReason.SELF, perms.UngatedReason.CAPABILITY}
        scope_gated: set[tuple[str, str, str]] = set()
        probed = 0
        for operation in iter_operations(api):
            if operation.method == "GET":
                continue
            gate = gate_of(operation.view_func)
            # Chunk 3 adds the first writes under these prefixes: the two problem reports,
            # which write no library row at all, and the re-verification stamp, the single
            # sanctioned exception (INV-S8). What ID-S21 claims is not that no such route
            # exists but that no key reaches one, so each is required to carry a gate and is
            # then probed with the all-scopes key below. Which function each may reach is
            # pinned separately by the library fence (apps/shared/tests_library_fence.py).
            # c8-participants adds a bank's own write under /obligations whose gate is in its
            # logic (leaving one's own participation needs no permission, D-19): it is declared
            # in UNGATED_BY_DESIGN, which the route-permissions guard reviews, and it is probed
            # with every key below like a gated one.
            ungated = perms.UNGATED_BY_DESIGN.get((operation.method, operation.path))
            under_library = operation.path.startswith(library_paths)
            if under_library:
                self.assertTrue(gate is not None or ungated is not None, f"an ungated write under {operation.path}")
            if gate is not None and gate.kind == "scope":
                # An agent-writable route: AGENT_WRITABLE_ROUTES above is the review hook.
                scope_gated.add((operation.method, operation.path, gate.value))
                continue
            if gate is None and not under_library and (ungated is None or ungated.reason not in session_bound):
                continue  # a public bootstrap step (code request, sign-in) is no grant to anything
            with self.subTest(route=f"{operation.method} {operation.path}"):
                url = "/api/v1" + re.sub(r"\{[^}]+\}", "00000000-0000-4000-8000-000000000001", operation.path)
                for key in (platform, bank):
                    for headers in ({"HTTP_AUTHORIZATION": f"Bearer {key.plain_key}"}, {"HTTP_X_API_KEY": key.plain_key}):
                        response = self.client.generic(operation.method, url, data="{}", content_type="application/json", **headers)
                        self.assertIn(response.status_code, (401, 403), "a key reached a route it must not")
                probed += 1
        self.assertGreater(probed, 10)
        # The routes a key may write are named one by one, never waved through by their
        # decorator: a new one fails here until it is listed and reviewed.
        self.assertEqual(
            scope_gated,
            AGENT_WRITABLE_ROUTES,
            "a route an API key's scope may write was added, removed or regated; list it in "
            "AGENT_WRITABLE_ROUTES with the reason that scope may make that call (ID-10, AC-PRO1)",
        )

    def test_id_s22(self) -> None:
        """ID-S22

        The security log records sign-ins, failures, enrolments, recoveries and key use (ID-11).
        """
        user, authenticator, _, _ = self._enrol()  # enrolled
        _, token = self._invite("nils@bank.example")
        self._open_and_get_code(token)
        self._verify_code("nils@bank.example", "000000")  # code_failed
        self._sign_in(authenticator)  # signin
        key = factories.api_key(self.tenant)
        api_keys_logic.resolve_api_key(key.plain_key)  # key_used
        self._post(f"/tenant/members/{user.id}/reissue-enrolment", **sign_in(self.admin, tenant=self.tenant, step_up=True))  # reenrolment_issued
        listed = self.client.get("/api/v1/tenant/security-log?limit=100", **sign_in(self.admin, tenant=self.tenant))
        self.assertEqual(listed.status_code, 200, listed.content)
        items = listed.json()["items"]
        events = {item["event"] for item in items}
        for expected in ("code_sent", "code_failed", "enrolled", "signin", "key_used", "reenrolment_issued", "session_revoked"):
            self.assertIn(expected, events)
        for item in items:
            for field in ("occurredAt", "method", "success", "ip", "userAgent"):
                self.assertIn(field, item)
        signin = next(item for item in items if item["event"] == "signin")
        self.assertEqual((signin["method"], signin["userId"], signin["success"]), ("passkey", str(user.id), True))
        # Only security.manage reads it; and the table refuses update and delete.
        reader = factories.member(self.tenant, roles=("reader",)).user  # the re-enrolled person signs in to nothing until she enrols again
        self.assertEqual(self.client.get("/api/v1/tenant/security-log", **sign_in(reader, tenant=self.tenant)).status_code, 403)
        row = LoginEvent.objects.filter(tenant=self.tenant).order_by("id").first()
        assert row is not None
        with connection.cursor() as cursor:
            with self.assertRaises(DatabaseError) as caught:
                with transaction.atomic():
                    cursor.execute("UPDATE login_event SET success = NOT success WHERE id = %s", [row.id])
            self.assertIn("append-only", str(caught.exception))
            with self.assertRaises(DatabaseError):
                with transaction.atomic():
                    cursor.execute("DELETE FROM login_event WHERE id = %s", [row.id])

    @skip("pending: ID-S23 (ID-12, chunk 13)")
    def test_id_s23(self) -> None:
        """ID-S23

        SSO and SCIM never introduce a password (ID-12).
        """

    @skip("pending: ID-S24 (ID-13, chunk 13)")
    def test_id_s24(self) -> None:
        """ID-S24

        A tenant IP allow-list blocks other addresses (ID-13).
        """

    def test_id_s26(self) -> None:
        """ID-S26

        A denied request answers a structured 403 the UI renders as is (ID-09).
        """
        reader = factories.member(self.tenant, roles=("reader",)).user
        # The triage endpoint lands in chunk 9; the members list is the gated route that
        # exists, and the shape is what the Restricted screen renders.
        response = self.client.get("/api/v1/tenant/members", **sign_in(reader, tenant=self.tenant))
        self.assertEqual(response.status_code, 403)
        self.assertEqual(response["Content-Type"], "application/problem+json")
        body = response.json()
        self.assertEqual(body["status"], 403)
        self.assertEqual(body["code"], "permission_denied")
        self.assertEqual(body["requiredPermission"], perms.MEMBERS_MANAGE)
        self.assertTrue(body["detail"])
        self.assertTrue(body["title"])

    @skip("pending: ID-S27 (ID-12, chunk 13)")
    def test_id_s27(self) -> None:
        """ID-S27

        SSO proves who a person is and never opens a session on its own (ID-12).
        """

    @skip("pending: ID-S28 (ID-12, chunk 13)")
    def test_id_s28(self) -> None:
        """ID-S28

        A SCIM key carries one scope and its default role holds no admin permission (ID-12).
        """

    @skip("pending: ID-S29 (ID-07, chunk 11)")
    def test_id_s29(self) -> None:
        """ID-S29

        A stricter passkey policy binds new passkeys now and old ones from its notice date (ID-07).
        """

    def test_id_s30(self) -> None:
        """ID-S30

        Platform staff may be a bank's member too (ID-01, ID-02, ID-03, D-122).
        """
        # At invitation: an address that already holds a platform role is invited like
        # anyone else.
        staff = factories.platform_user(roles=("library_editor",), email="editor@platform.example")
        invited = self._post("/tenant/members", {"email": staff.email, "roleKeys": ["reader"]}, **sign_in(self.admin, tenant=self.tenant, step_up=True))
        self.assertEqual(invited.status_code, 201, invited.content)
        self.assertEqual(MockMailer.sent[-1].to, staff.email)
        self.activate(self.tenant)
        self.assertTrue(Invitation.objects.filter(tenant=self.tenant, email=staff.email).exists())

        # At enrolment: the platform role arrived after the invitation went out, and the
        # enrolment goes through into the bank.
        _, token = self._invite("late@bank.example")
        code = self._open_and_get_code(token)
        late = User.objects.get(email="late@bank.example")
        roles_logic.ensure_platform_roles()
        PlatformRoleAssignment.objects.create(user=late, role=PlatformRole.objects.get(key="library_editor"))
        verified = self._verify_code("late@bank.example", code)
        self.assertEqual(verified.status_code, 200, verified.content)
        registered = self._register(verified.json()["accessToken"], SoftwareAuthenticator())
        self.assertEqual(registered.status_code, 201, registered.content)
        self.assertEqual(WebAuthnCredential.objects.filter(user=late).count(), 1)
        self.activate(self.tenant)
        self.assertTrue(Membership.objects.filter(tenant=self.tenant, user=late, deactivated_at__isnull=True).exists())
        # The full session is the bank's and carries the membership's grants alone.
        me = self.client.get("/api/v1/me", **self._bearer(registered.json()["accessToken"])).json()
        self.assertEqual(me["tenant"]["id"], str(self.tenant.id))
        self.assertEqual(me["platformRoles"], [])
        self.assertTrue(set(me["permissions"]) <= perms.TENANT_PERMISSIONS)
        self.assertNotIn(perms.PROPOSALS_REVIEW, me["permissions"])

    def test_id_s31(self) -> None:
        """ID-S31

        The review scope reaches the queue and never a library row (ID-10, AC-PRO1, AC-ID3).
        """
        import uuid

        from apps.agents import testing as agents_testing
        from apps.library import testing as build
        from apps.library.seeds import seed_jurisdictions
        from apps.proposals.models import Proposal, ProposalStatus
        from apps.shared.audit import Actor
        from apps.taxonomy.models import Flag
        from apps.taxonomy.seeds import seed_library_vocabularies, seed_taxonomy_terms, seed_term_dimensions
        from apps.taxonomy.tenant_hooks import ensure_tenant_vocabularies

        seed_jurisdictions()
        seed_library_vocabularies()
        seed_term_dimensions()
        seed_taxonomy_terms()
        ensure_tenant_vocabularies(self.tenant, actor=Actor.system("test"))
        tenancy.clear_tenant()  # a library record belongs to no tenant
        obligation = build.obligation(build.instrument(key="id-s31-instrument", regime="regime:securities"), key="obl-id-s31")
        self.activate(self.tenant)

        # bleqq's own filing agent: a bank's proposal is approved by a person, never by an
        # agent (review 2026-11-11 S-3), so the agent reviewer below decides platform filings.
        tenancy.clear_tenant()
        proposer_key = agents_testing.agent_key(scopes=("proposals:write",))
        filed_under = str(agents_testing.platform_run(key=proposer_key).id)
        agent_headers = {"HTTP_X_API_KEY": proposer_key.plain_key}
        # An agent approves an obligation version and a vocabulary row, both records that
        # name the agent that confirmed them (D-79), and rejects a second list proposal.
        made = self._post(
            "/proposals",
            {
                "kind": "new_obligation_version",
                "title": "Refresh the wording against the source",
                "targetType": "obligation",
                "targetId": str(obligation.id),
                "payload": {"summaries": {"en": "The duty as the source now reads it."}, "originalLanguage": "en", "isMachine": True},
                "fieldSources": {"summaries.en": "https://www.fi.se/"},
                "agentRunId": filed_under,
            },
            **agent_headers,
        )
        self.assertEqual(made.status_code, 201, made.content)
        second = self._post(
            "/proposals",
            {"kind": "vocabulary_create", "title": "Add the flag Sanctioned", "payload": {"list": "flag", "key": "sanctioned", "labels": {"en": "Sanctioned"}}, "agentRunId": filed_under},
            **agent_headers,
        )
        self.assertEqual(second.status_code, 201, second.content)
        listed_value = self._post(
            "/proposals",
            {"kind": "vocabulary_create", "title": "Add the flag Client money", "payload": {"list": "flag", "key": "client_money", "labels": {"en": "Client money"}}, "agentRunId": filed_under},
            **agent_headers,
        )
        self.assertEqual(listed_value.status_code, 201, listed_value.content)

        # A bank's key holding proposals:review, written straight to the table as no route
        # would write it, is refused on the list, approve and reject alike, and the proposals
        # it tried to decide are untouched: the scope is platform-only at the gate too.
        # It is refused whatever it sends: a bank's key opens no run (item 14), so the run it
        # names is one it never opened, and the gate answers before the run is looked at.
        self.activate(self.tenant)
        rogue = {"HTTP_X_API_KEY": factories.api_key(self.tenant, scopes=(perms.SCOPE_PROPOSALS_REVIEW,)).plain_key}
        claimed = {"decision": agents_testing.DECISION, "agentRunId": str(uuid.uuid4())}
        for refused in (
            self.client.get("/api/v1/proposals", **rogue),
            self._post(f"/proposals/{made.json()['id']}/approve", {"note": "Agreed.", **claimed}, **rogue),
            self._post(f"/proposals/{second.json()['id']}/reject", {"rejectionCode": "duplicate", "note": "Already exists.", **claimed}, **rogue),
        ):
            self.assertEqual(refused.status_code, 403, refused.content)
            self.assertEqual(refused.json()["requiredPermission"], perms.SCOPE_PROPOSALS_REVIEW)
        tenancy.clear_tenant()  # the rogue key's requests activated its tenant; proposals are the platform's
        self.assertEqual(
            sorted(Proposal.objects.filter(pk__in=[made.json()["id"], second.json()["id"]]).values_list("status", flat=True)),
            [ProposalStatus.OPEN.value, ProposalStatus.OPEN.value],
        )
        self.assertEqual(list(obligation.versions.values_list("version_number", flat=True)), [1])

        # A platform key bound to an agent definition, holding proposals:review, reads the
        # queue and approves, corrects or rejects a proposal it did not file, each decision
        # carrying the model call behind it in an open run of its own (D-80).
        reviewer_key = agents_testing.reviewer_api_key()
        reviewer = {"HTTP_X_API_KEY": reviewer_key.plain_key}
        sent = agents_testing.decision(reviewer_key)
        listed = self.client.get("/api/v1/proposals?status=open", **reviewer)
        self.assertEqual(listed.status_code, 200, listed.content)
        self.assertIn(made.json()["id"], [row["id"] for row in listed.json()["items"]])
        approved = self._post(f"/proposals/{made.json()['id']}/approve", {"note": "Agreed.", **sent}, **reviewer)
        self.assertEqual(approved.status_code, 200, approved.content)
        self.assertEqual(
            sorted(obligation.versions.values_list("version_number", flat=True)), [1, 2], "the change reached the library only through apply"
        )
        rejected = self._post(f"/proposals/{second.json()['id']}/reject", {"rejectionCode": "duplicate", "note": "Already exists.", **sent, "decision": agents_testing.REJECTION_DECISION}, **reviewer)
        self.assertEqual(rejected.status_code, 200, rejected.content)
        self.assertFalse(Flag.objects.filter(key="sanctioned").exists())
        tenancy.clear_tenant()
        value = self._post(f"/proposals/{listed_value.json()['id']}/approve", {"note": "Agreed.", **sent}, **reviewer)
        self.assertEqual(value.status_code, 200, value.content)
        tenancy.clear_tenant()
        flag = Flag.objects.get(key="client_money")
        self.assertEqual(
            (flag.verified_origin, flag.verified_by_agent_id, str(flag.applied_by_proposal_id)),
            ("agent", reviewer_key.agent.id, listed_value.json()["id"]),
            "the change reached the library only through apply, stamped as the agent's",
        )

        # A key without proposals:review answers 403 naming the missing scope; every
        # instrument, provision, obligation and vocabulary route it might try to write
        # directly answers 403 or does not exist, exactly as ID-S21 already proves for
        # every scope (AC-PRO1).
        no_scope = factories.api_key(self.tenant, scopes=("changes:write",))
        denied = self.client.get("/api/v1/proposals", **{"HTTP_X_API_KEY": no_scope.plain_key})
        self.assertEqual(denied.status_code, 403, denied.content)
        self.assertEqual(denied.json()["requiredPermission"], perms.SCOPE_PROPOSALS_REVIEW)
        self.assertEqual(self._post("/vocab/flag", {"labels": {"en": "x"}}, **reviewer).status_code, 401)

        # A key tries a step-up: there is no path for it. A key holds no assertion, and the
        # review routes ask for none: the ceremony itself answers unauthenticated to a key.
        self.assertEqual(self._post("/auth/step-up/options", **reviewer).status_code, 401)

        # A tenant key carrying proposals:review is refused: the scope is platform-only.
        headers = sign_in(self.admin, tenant=self.tenant, step_up=True)
        refused = self._post("/tenant/api-keys", {"name": "Rogue reviewer", "scopes": [perms.SCOPE_PROPOSALS_REVIEW]}, **headers)
        self.assertEqual(refused.status_code, 422, refused.content)

    def test_id_s32(self) -> None:
        """ID-S32

        A member marks the library as seen and only their own bookmark moves (PRO-03, AUD-01, AC-AUD1).
        """
        self.activate(self.tenant)
        mine = Membership.objects.get(tenant=self.tenant, user=self.admin)
        mine.last_visit_at = SEEN_BEFORE
        mine.save(update_fields=["last_visit_at"])
        editor = factories.platform_user(roles=("library_editor",), email="editor@bleqq.test")

        seen = self._post("/me/visit", **sign_in(self.admin, tenant=self.tenant))

        self.assertEqual(seen.status_code, 204, seen.content)
        self.activate(self.tenant)
        mine.refresh_from_db()
        assert mine.last_visit_at is not None
        self.assertGreater(mine.last_visit_at, SEEN_BEFORE)
        self.assertIsNone(Membership.objects.get(tenant=self.tenant, user=self.second_admin).last_visit_at)
        visits = list(AuditEvent.objects.filter(action="member.visited"))
        self.assertEqual([(row.tenant_id, row.actor_id) for row in visits], [(self.tenant.id, self.admin.id)])
        self.assertEqual(visits[0].before["lastVisitAt"], SEEN_BEFORE.isoformat())
        self.assertEqual(visits[0].after["lastVisitAt"], mine.last_visit_at.isoformat())

        # Platform staff hold no membership, so there is no bookmark of theirs to move.
        refused = self._post("/me/visit", **sign_in(editor))

        self.assertEqual(refused.status_code, 404, refused.content)
        self.assertEqual(refused.json()["code"], "not_found")
        self.activate(self.tenant)
        self.assertEqual(AuditEvent.objects.filter(action="member.visited").count(), 1)

    def test_id_s33(self) -> None:
        """ID-S33

        Platform staff re-enrol through the owner's shell (ID-05).
        """
        MockMailer.reset()
        user = factories.platform_user(roles=("platform_admin", "library_editor"), email="root@bleqq.test")
        factories.passkey(user)
        factories.passkey(user, nickname="Phone")
        sign_in(user, tenant=None)
        out = StringIO()
        call_command("bootstrap_platform", "--admin-email", "Root@Bleqq.test", "--reenrol", stdout=out)
        user.refresh_from_db()
        self.assertEqual(user.status, "invited")
        self.assertFalse(invitation_logic.has_live_passkey(user), "the emailed code works again only with no live passkey")
        self.assertFalse(UserSession.objects.filter(user=user, revoked_at__isnull=True).exists())
        self.assertEqual(sorted(PlatformRoleAssignment.objects.filter(user=user).values_list("role__key", flat=True)), ["library_editor", "platform_admin"])
        invitation = Invitation.objects.get(email="root@bleqq.test", accepted_at__isnull=True, revoked_at__isnull=True)
        self.assertIsNone(invitation.tenant_id)
        self.assertEqual(invitation.kind, InvitationKind.REENROLMENT.value)
        self.assertEqual(MockMailer.sent[-1].to, "root@bleqq.test")
        row = AuditEvent.objects.get(action="platform_staff.enrolment_reissued", subject_id=user.id)
        self.assertIsNone(row.tenant_id)
        self.assertEqual(row.actor_type, "system")
        self.assertEqual((row.after["sessionsRevoked"], row.after["passkeysRetired"]), (1, 2))
        self.assertTrue(LoginEvent.objects.filter(user=user, event="reenrolment_issued", success=True).exists())
        self.assertIn("2 passkey(s) retired", out.getvalue())
        self.assertIn("platform roles: library_editor, platform_admin\n", out.getvalue())
        self.assertIn("/invite#", out.getvalue())

    # --- D-122: one account, both zones, one zone per session ------------------------------
    def _dual(self, email: str = "alex@bank.example") -> tuple[User, SoftwareAuthenticator]:
        """A bank admin of `self.tenant` who is a platform admin too, with a real passkey."""
        user = factories.member(self.tenant, roles=("admin",), user_row=factories.user(email=email, name="Alex Berg")).user
        roles_logic.ensure_platform_roles()
        PlatformRoleAssignment.objects.create(user=user, role=PlatformRole.objects.get(key="platform_admin"))
        return user, self._admin_with_passkey(user)

    def _switch(self, access_token: str, tenant_id: Any) -> Any:
        return self._post("/me/context", {"tenantId": None if tenant_id is None else str(tenant_id)}, **self._bearer(access_token))

    def test_id_s34(self) -> None:
        """ID-S34

        A person who works in a bank and the console switches between them with a passkey (ID-04, ID-06, ID-11, D-122).
        """
        user, authenticator = self._dual()
        signed_in = self._sign_in(authenticator)
        self.assertEqual(signed_in.status_code, 200, signed_in.content)
        bank_token = signed_in.json()["accessToken"]
        me = self.client.get("/api/v1/me", **self._bearer(bank_token)).json()
        self.assertEqual(me["tenant"]["id"], str(self.tenant.id))
        self.assertEqual(
            me["contexts"],
            [{"tenantId": str(self.tenant.id), "tenantName": self.tenant.name, "current": True}, {"tenantId": None, "tenantName": None, "current": False}],
        )

        # Without a fresh step-up nothing moves.
        refused = self._switch(bank_token, None)
        self.assertEqual(refused.status_code, 403, refused.content)
        self.assertEqual(refused.json()["code"], "step_up_required")
        self.assertEqual(self.client.get("/api/v1/me", **self._bearer(bank_token)).status_code, 200)

        # Stepped up, the switch answers a console session like a sign-in.
        self.assertEqual(self._step_up(bank_token, authenticator).status_code, 200)
        self.activate(self.tenant)
        bank_session = UserSession.objects.get(user=user, tenant=self.tenant, revoked_at__isnull=True)
        # The audit-asserting client counts rows in the zone the test stands in, which the
        # switch leaves for the console: count from there.
        tenancy.clear_tenant()
        switched = self._switch(bank_token, None)
        self.assertEqual(switched.status_code, 200, switched.content)
        self.assertEqual(switched.json()["sessionKind"], "full")
        self.assertIn(COOKIE, switched.cookies)
        self.assertTrue(switched.cookies[COOKIE]["httponly"])
        self.assertEqual(switched.cookies[COOKIE]["samesite"], "Strict")
        console_token = switched.json()["accessToken"]
        console_me = self.client.get("/api/v1/me", **self._bearer(console_token)).json()
        self.assertIsNone(console_me["tenant"])
        self.assertEqual([role["key"] for role in console_me["platformRoles"]], ["platform_admin"])
        self.assertEqual([row["current"] for row in console_me["contexts"]], [False, True])
        # The bank session is over, and so is its token.
        self.activate(self.tenant)
        bank_session.refresh_from_db()
        self.assertEqual(bank_session.revoked_reason, "context_switched")
        self.assertEqual(self.client.get("/api/v1/me", **self._bearer(bank_token)).status_code, 401)
        # The new cookie refreshes the console session (from no bank, as a request starts).
        tenancy.clear_tenant()
        refreshed = self._post("/auth/refresh", **self._cookie(switched.cookies[COOKIE].value))
        self.assertEqual(refreshed.status_code, 200, refreshed.content)
        self.assertIsNone(refreshed.json()["me"]["tenant"])
        # The security log: a passkey sign-in to the console; the audit: the revocation in
        # the bank, the switch with its step-up in the console.
        tenancy.clear_tenant()
        console_session = UserSession.objects.get(user=user, tenant__isnull=True, revoked_at__isnull=True)
        signin = LoginEvent.objects.get(user=user, event="signin", failure_reason="context_switched")
        self.assertIsNone(signin.tenant_id)
        switch_row = AuditEvent.objects.get(action="session.context_switched", subject_id=console_session.id)
        self.assertIsNone(switch_row.tenant_id)
        self.assertIsNotNone(switch_row.step_up_assertion_id)
        self.assertEqual(switch_row.before, {"sessionId": str(bank_session.id)})
        self.activate(self.tenant)
        revoked_row = AuditEvent.objects.get(action="session.revoked", subject_id=bank_session.id)
        self.assertEqual((revoked_row.tenant_id, revoked_row.after), (self.tenant.id, {"reason": "context_switched"}))

        # The step-up stayed with the bank session: going back needs a new one.
        again = self._switch(console_token, self.tenant.id)
        self.assertEqual(again.status_code, 403, again.content)
        self.assertEqual(again.json()["code"], "step_up_required")
        self.assertEqual(self._step_up(console_token, authenticator).status_code, 200)
        back = self._switch(console_token, self.tenant.id)
        self.assertEqual(back.status_code, 200, back.content)
        back_me = self.client.get("/api/v1/me", **self._bearer(back.json()["accessToken"])).json()
        self.assertEqual(back_me["tenant"]["id"], str(self.tenant.id))
        self.assertIsNone(back_me["stepUpValidUntil"], "a switch is not a step-up")
        tenancy.clear_tenant()
        console_session.refresh_from_db()
        self.assertEqual(console_session.revoked_reason, "context_switched")
        self.assertEqual(self.client.get("/api/v1/me", **self._bearer(console_token)).status_code, 401)

        # From one bank to another: the request runs in the first bank's zone, and the new
        # session lands in the second with the second's grants alone.
        second = factories.tenant(slug="second-bank")
        factories.member(second, roles=("reader",), user_row=user)
        bank_token = back.json()["accessToken"]
        self.assertEqual(self._step_up(bank_token, authenticator).status_code, 200)
        self.activate(self.tenant)
        first_session = UserSession.objects.get(user=user, tenant=self.tenant, revoked_at__isnull=True)
        self.activate(second)  # the audit-asserting client counts in the zone the switch enters
        moved = self._switch(bank_token, second.id)
        self.assertEqual(moved.status_code, 200, moved.content)
        moved_me = self.client.get("/api/v1/me", **self._bearer(moved.json()["accessToken"])).json()
        self.assertEqual(moved_me["tenant"]["id"], str(second.id))
        self.assertEqual([role["key"] for role in moved_me["roles"]], ["reader"])
        self.assertNotIn(perms.MEMBERS_MANAGE, moved_me["permissions"])
        self.assertFalse(set(moved_me["permissions"]) & perms.PLATFORM_PERMISSIONS)
        self.assertEqual([row["current"] for row in moved_me["contexts"]], [False, True, False])
        self.activate(second)
        second_session = UserSession.objects.get(user=user, tenant=second, revoked_at__isnull=True)
        switch_row = AuditEvent.objects.get(action="session.context_switched", subject_id=second_session.id)
        self.assertEqual(switch_row.tenant_id, second.id)
        self.assertNotIn(str(self.tenant.id), str(switch_row.before) + str(switch_row.after) + switch_row.summary)
        self.activate(self.tenant)
        first_session.refresh_from_db()
        self.assertEqual(first_session.revoked_reason, "context_switched")
        revoked_row = AuditEvent.objects.get(action="session.revoked", subject_id=first_session.id)
        self.assertEqual(revoked_row.tenant_id, self.tenant.id)
        self.assertNotIn(str(second.id), str(revoked_row.before) + str(revoked_row.after) + revoked_row.summary)
        self.assertEqual(self.client.get("/api/v1/me", **self._bearer(bank_token)).status_code, 401)

    def test_id_s35(self) -> None:
        """ID-S35

        Each session of an account in both zones holds its own zone's grants only (ID-09, D-122).
        """
        user, _ = self._dual()
        bank = sign_in(user, tenant=self.tenant)
        refused = self.client.get("/api/v1/console/tenants", **bank)
        self.assertEqual(refused.status_code, 403, refused.content)
        me = self.client.get("/api/v1/me", **bank).json()
        self.assertEqual(me["platformRoles"], [])
        self.assertFalse(set(me["permissions"]) & perms.PLATFORM_PERMISSIONS)
        self.assertIn(perms.MEMBERS_MANAGE, me["permissions"])

        console = sign_in(user, tenant=None)
        self.assertEqual(self.client.get("/api/v1/tenant", **console).status_code, 404)
        self.assertEqual(self.client.get("/api/v1/tenant/members", **console).status_code, 403)
        me = self.client.get("/api/v1/me", **console).json()
        self.assertIsNone(me["tenant"])
        self.assertEqual(me["roles"], [])
        self.assertFalse(set(me["permissions"]) & perms.TENANT_PERMISSIONS)
        self.assertIn(perms.TENANTS_MANAGE, me["permissions"])

    def test_id_s36(self) -> None:
        """ID-S36

        A switch reaches only a place the person holds (ID-06, D-122).
        """
        other = factories.tenant(slug="other-bank")
        left = factories.tenant(slug="left-bank")
        membership = factories.member(left, roles=("reader",), user_row=self.admin)
        membership.deactivated_at = timezone.now()
        membership.save(update_fields=["deactivated_at"])
        headers = sign_in(self.admin, tenant=self.tenant, step_up=True)
        token = headers["HTTP_AUTHORIZATION"].split(" ", 1)[1]
        sessions_before = UserSession.objects.filter(user=self.admin).count()
        for target in (None, other.id, left.id, self.tenant.id):
            with self.subTest(target=target):
                refused = self._switch(token, target)
                self.assertEqual(refused.status_code, 404, refused.content)
                self.assertEqual(refused.json()["code"], "not_found")
        self.activate(self.tenant)
        self.assertEqual(UserSession.objects.filter(user=self.admin).count(), sessions_before)
        me = self.client.get("/api/v1/me", **headers).json()
        self.assertEqual(me["contexts"], [{"tenantId": str(self.tenant.id), "tenantName": self.tenant.name, "current": True}])
        # The body says where, always: a missing tenantId is not read as the console.
        missing = self._post("/me/context", {}, **headers)
        self.assertEqual(missing.status_code, 422, missing.content)

    def test_id_s37(self) -> None:
        """ID-S37

        The bank sees a member who is platform staff (ID-09, ID-11, AUD-01, D-122).
        """
        anna = factories.member(self.tenant, roles=("reader",), user_row=factories.user(email=ANNA, name="Anna Berg")).user
        factories.passkey(anna)
        sign_in(anna, tenant=self.tenant)
        MockMailer.reset()
        out = StringIO()
        call_command("bootstrap_platform", "--admin-email", ANNA, "--role", "library_editor", "--yes", stdout=out)
        self.assertEqual(list(PlatformRoleAssignment.objects.filter(user=anna).values_list("role__key", flat=True)), ["library_editor"])
        self.assertEqual(MockMailer.sent, [], "an enrolled member switches; no invitation is needed")
        self.assertIn("no invitation sent", out.getvalue())
        tenancy.clear_tenant()
        self.assertFalse(Invitation.objects.filter(email=ANNA, tenant__isnull=True).exists())
        self.assertEqual(AuditEvent.objects.filter(action="platform_role.assigned", subject_id=anna.id, tenant__isnull=True).count(), 1)
        self.activate(self.tenant)
        in_bank = AuditEvent.objects.get(action="platform_role.assigned", subject_id=anna.id, tenant=self.tenant)
        self.assertEqual(in_bank.after["role"], "library_editor")

        # Admin > Members marks Anna, and nobody else.
        listed = self.client.get("/api/v1/tenant/members", **sign_in(self.admin, tenant=self.tenant)).json()["items"]
        self.assertEqual({row["email"] for row in listed if row["platformStaff"]}, {ANNA})
        detail = self.client.put(
            f"/api/v1/tenant/members/{anna.id}/teams", data={"teams": []}, content_type="application/json", **sign_in(self.admin, tenant=self.tenant)
        )
        self.assertTrue(detail.json()["platformStaff"], detail.content)

        # Re-enrolment from the shell, which stands in no bank, ends her bank session too, and
        # the bank is told.
        tenancy.clear_tenant()
        call_command("bootstrap_platform", "--admin-email", ANNA, "--reenrol", stdout=StringIO())
        self.activate(self.tenant)
        self.assertFalse(UserSession.objects.filter(user=anna, tenant=self.tenant, revoked_at__isnull=True).exists())
        reissued = AuditEvent.objects.get(action="platform_staff.enrolment_reissued", subject_id=anna.id, tenant=self.tenant)
        self.assertEqual(reissued.after, {"sessionsRevoked": 1, "passkeysRetired": 1, "tokensRevoked": 0})

    def test_id_s38(self) -> None:
        """ID-S38

        Four eyes holds across the two zones of one account (ID-06, TEN-06, PRO-02, D-122).
        """
        from apps.library.seeds import seed_jurisdictions
        from apps.proposals.models import Proposal, ProposalStatus
        from apps.taxonomy.seeds import seed_library_vocabularies
        from apps.tenants.models import SupportAccess

        user, _ = self._dual()
        PlatformRoleAssignment.objects.create(user=user, role=PlatformRole.objects.get(key="library_editor"))
        self.activate(self.tenant)
        membership = Membership.objects.get(tenant=self.tenant, user=user)
        for role in roles_logic.roles_by_keys(self.tenant.id, ["compliance_officer"]):
            membership.roles.add(role, through_defaults={"tenant": self.tenant})

        # Support access asked for from the console, approved from the bank: refused.
        console = sign_in(user, tenant=None)
        requested = self._post(
            f"/console/tenants/{self.tenant.id}/support-access", {"purpose": "The watch feed stopped updating.", "hours": 2}, **console
        )
        self.assertEqual(requested.status_code, 201, requested.content)
        grant = requested.json()["id"]
        refused = self._post(f"/tenant/support-access/{grant}/approve", **sign_in(user, tenant=self.tenant, step_up=True))
        self.assertEqual(refused.status_code, 409, refused.content)
        self.assertEqual(refused.json()["code"], "four_eyes_violation")
        self.activate(self.tenant)
        self.assertIsNone(SupportAccess.objects.get(pk=grant).approved_by_id)

        # A library proposal filed from the bank, approved from the console: refused.
        seed_jurisdictions()
        seed_library_vocabularies()
        filed = self._post(
            "/proposals",
            {
                "kind": "vocabulary_create",
                "title": "Add the flag Client money",
                "payload": {"list": "flag", "key": "client_money", "labels": {"en": "Client money", "sv": "Kundmedel"}, "usageNote": "Safeguarding of client funds."},
                "sourceLabel": "FFFS 2017:2",
                "sourceUrl": "https://www.fi.se/",
            },
            **sign_in(user, tenant=self.tenant),
        )
        self.assertEqual(filed.status_code, 201, filed.content)
        own = self._post(f"/proposals/{filed.json()['id']}/approve", {}, **sign_in(user, tenant=None, step_up=True))
        self.assertEqual(own.status_code, 409, own.content)
        self.assertEqual(own.json()["code"], "four_eyes_violation")
        tenancy.clear_tenant()
        self.assertEqual(Proposal.objects.get(pk=filed.json()["id"]).status, ProposalStatus.OPEN.value)

    def test_id_s39(self) -> None:
        """ID-S39

        A person who already holds a passkey joins a bank that invited them (ID-01, ID-03, ID-06, AC-ID1, D-122).
        """
        from apps.shared.audit import Actor

        staff = factories.platform_user(roles=("platform_admin",), email="alex@platform.example")
        authenticator = self._admin_with_passkey(staff)
        _, token = self._invite(staff.email, roles=("reader",))

        # The code path stays shut: opening the link and asking for a code send nothing.
        MockMailer.reset()
        self.assertEqual(self._post("/auth/invitations/open", {"token": token}).status_code, 202)
        self.assertEqual(self._post("/auth/code/request", {"email": staff.email}).status_code, 202)
        self.assertEqual(MockMailer.sent, [])
        # The refusal names an account, so it goes to the platform's security log and never
        # to the inviting bank's (review 2026-11-11 L-2).
        self.activate(self.tenant)
        self.assertFalse(LoginEvent.objects.filter(user=staff, tenant=self.tenant, event="code_refused_enrolled").exists())
        tenancy.clear_tenant()
        self.assertTrue(LoginEvent.objects.filter(user=staff, tenant__isnull=True, event="code_refused_enrolled").exists())

        # Signed in with the passkey, the session is the console's; joining needs a step-up.
        tenancy.clear_tenant()  # a sign-in starts in no bank, as a request does
        signed_in = self._sign_in(authenticator)
        self.assertEqual(signed_in.status_code, 200, signed_in.content)
        console_token = signed_in.json()["accessToken"]
        refused = self._post("/me/invitations/accept", {"token": token}, **self._bearer(console_token))
        self.assertEqual(refused.status_code, 403, refused.content)
        self.assertEqual(refused.json()["code"], "step_up_required")

        # Someone signed in as another address is told the link is gone, as for a token that
        # names nothing, so the answer never says whether the token exists.
        self.assertEqual(self._step_up(console_token, authenticator).status_code, 200)
        for headers, sent in ((sign_in(self.second_admin, tenant=self.tenant, step_up=True), token), (self._bearer(console_token), "no-such-token")):
            with self.subTest(sent=sent):
                other = self._post("/me/invitations/accept", {"token": sent}, **headers)
                self.assertEqual(other.status_code, 410, other.content)
                self.assertEqual(other.json()["code"], "invitation_expired")
        self.activate(self.tenant)
        self.assertIsNone(Invitation.objects.get(email=staff.email, tenant=self.tenant).accepted_at)
        self.assertFalse(Membership.objects.filter(tenant=self.tenant, user=staff).exists())

        # Stepped up, the person joins with the invitation's roles, and the bank records it.
        joined = self._post("/me/invitations/accept", {"token": token}, **self._bearer(console_token))
        self.assertEqual(joined.status_code, 200, joined.content)
        self.assertEqual(joined.json(), {"tenantId": str(self.tenant.id), "tenantName": self.tenant.name})
        self.activate(self.tenant)
        invitation = Invitation.objects.get(email=staff.email, tenant=self.tenant)
        self.assertEqual(invitation.accepted_user_id, staff.id)
        membership = Membership.objects.get(tenant=self.tenant, user=staff, deactivated_at__isnull=True)
        self.assertEqual(list(membership.roles.values_list("key", flat=True)), ["reader"])
        self.assertTrue(LoginEvent.objects.filter(user=staff, tenant=self.tenant, event="enrolled", failure_reason="invitation_accepted").exists())
        accepted_row = AuditEvent.objects.get(action="invitation.accepted", subject_id=invitation.id)
        self.assertEqual(accepted_row.tenant_id, self.tenant.id)
        self.assertIsNotNone(accepted_row.step_up_assertion_id)

        # The same step-up moves the session into the bank, which holds the reader's grants alone.
        switched = self._switch(console_token, self.tenant.id)
        self.assertEqual(switched.status_code, 200, switched.content)
        me = self.client.get("/api/v1/me", **self._bearer(switched.json()["accessToken"])).json()
        self.assertEqual(me["tenant"]["id"], str(self.tenant.id))
        self.assertEqual(me["platformRoles"], [])
        self.assertEqual(set(me["permissions"]), roles_logic.permissions_of(membership.roles.all()) & perms.TENANT_PERMISSIONS)

        # An accepted, expired or revoked invitation, and a re-enrolment, are refused alike.
        bank_token = switched.json()["accessToken"]
        self.assertEqual(self._step_up(bank_token, authenticator).status_code, 200)
        closed: dict[str, tuple[Any, str]] = {"accepted": (self.tenant, token)}
        for name in ("expired", "revoked", "reenrolment"):
            bank = factories.tenant(slug=f"id-s39-{name}")
            self.activate(bank)
            kind = InvitationKind.REENROLMENT if name == "reenrolment" else InvitationKind.INVITE
            issued = invitation_logic.create_invitation(
                tenant=bank, email=staff.email, roles=[], title="", invited_by=None, actor=Actor.system("test"), kind=kind
            )
            if name == "expired":
                Invitation.objects.filter(pk=issued.invitation.pk).update(expires_at=timezone.now() - timedelta(minutes=1))
            if name == "revoked":
                Invitation.objects.filter(pk=issued.invitation.pk).update(revoked_at=timezone.now())
            closed[name] = (bank, issued.token)
        for name, (bank, sent) in closed.items():
            with self.subTest(name):
                gone = self._post("/me/invitations/accept", {"token": sent}, **self._bearer(bank_token))
                self.assertEqual(gone.status_code, 410, gone.content)
                self.assertEqual(gone.json()["code"], "invitation_expired")
                self.activate(bank)
                self.assertEqual(Membership.objects.filter(user=staff).count(), 1 if bank == self.tenant else 0)

    # --- ACC: agent access credentials (acc-personal-grants) -------------------------------
    def _mint_token(self, user: User, body: dict[str, Any]) -> Any:
        return self._post("/me/tokens", body, **sign_in(user, tenant=self.tenant, step_up=True))

    def _token_body(self, scopes: list[str], **extra: Any) -> dict[str, Any]:  # compliance: allow-kwargs test helper building a request body
        return {"name": "Laptop coding agent", "scopes": scopes, "expiresAt": (timezone.now() + timedelta(days=30)).isoformat()} | extra

    def _calls(self, key_id: Any) -> list[Any]:
        from apps.governance.models import AgentAccessCall

        self.activate(self.tenant)
        return list(AgentAccessCall.objects.filter(api_key_id=key_id))

    def test_id_s40(self) -> None:
        """ID-S40

        A person lets a new device in with the code it shows and their passkey (ID-04, ID-06, D-135).
        Operations: startDeviceLink, deviceLinkStatus, claimDeviceLink, approveDeviceLink.
        """
        from apps.identity.models import DeviceLink, WebAuthnCredential

        authenticator = self._admin_with_passkey(self.admin)
        passkeys_before = set(WebAuthnCredential.objects.filter(user=self.admin).values_list("id", flat=True))

        # The phone is signed in and has just confirmed something else with its passkey.
        tenancy.clear_tenant()
        signed_in = self._sign_in(authenticator)
        self.assertEqual(signed_in.status_code, 200, signed_in.content)
        phone = signed_in.json()["accessToken"]
        self.assertEqual(self._step_up(phone, authenticator).status_code, 200)

        # The new device asks and shows its code; nothing is tied to anyone yet.
        started = self._post("/auth/device-links", HTTP_USER_AGENT=CHROME_ON_WINDOWS)
        self.assertEqual(started.status_code, 201, started.content)
        secret, code = started.json()["secret"], started.json()["code"]
        self.assertEqual(len(code), 8)
        link = DeviceLink.objects.get()
        self.assertNotIn(code, (link.code_hash, link.secret_hash))
        self.assertNotEqual(link.secret_hash, secret)
        status = self.client.get("/api/v1/auth/device-links/status", HTTP_X_DEVICE_LINK_SECRET=secret)
        self.assertEqual(status.status_code, 200, status.content)
        self.assertFalse(status.json()["approved"])
        early = self._post("/auth/device-links/claim", {"secret": secret})
        self.assertEqual(early.status_code, 409, early.content)
        self.assertEqual(early.json()["code"], "device_link_pending")

        # A confirmation made before the code existed does not approve it: the person must touch the passkey for this code.
        typed = f"{code[:4].lower()}-{code[4:].lower()}"
        stale = self._post("/me/device-links/approve", {"code": typed}, **self._bearer(phone))
        self.assertEqual(stale.status_code, 403, stale.content)
        self.assertEqual(stale.json()["code"], "step_up_required")
        MockMailer.reset()
        with self._later(seconds=1):
            self.assertEqual(self._step_up(phone, authenticator).status_code, 200)
            approved = self._post("/me/device-links/approve", {"code": typed}, **self._bearer(phone))
        self.assertEqual(approved.status_code, 200, approved.content)
        self.assertEqual(approved.json()["device"], "Chrome on Windows")
        self.activate(self.tenant)
        audit = AuditEvent.objects.get(action="device_link.approved")
        self.assertIsNotNone(audit.step_up_assertion_id)
        # The person is told at once, so a code they were tricked into approving is noticed.
        self.assertEqual([mail.to for mail in MockMailer.sent], [self.admin.email])
        self.assertIn("Chrome on Windows", MockMailer.sent[0].body)

        # A code works once, and one confirmation lets one device in.
        tenancy.clear_tenant()
        again = self._post("/me/device-links/approve", {"code": code}, **self._bearer(phone))
        self.assertEqual(again.status_code, 410, again.content)
        self.assertEqual(again.json()["code"], "device_link_expired")
        second = self._post("/auth/device-links").json()
        with self._later(seconds=2):
            reused = self._post("/me/device-links/approve", {"code": second["code"]}, **self._bearer(phone))
        self.assertEqual(reused.status_code, 403, reused.content)
        self.assertEqual(reused.json()["code"], "step_up_required")

        # The new device collects a session that can only register a passkey.
        tenancy.clear_tenant()
        self.assertTrue(self.client.get("/api/v1/auth/device-links/status", HTTP_X_DEVICE_LINK_SECRET=secret).json()["approved"])
        foreign = self._post("/auth/device-links/claim", {"secret": secret}, HTTP_ORIGIN="https://evil.example")
        self.assertEqual(foreign.status_code, 403, foreign.content)
        self.assertEqual(foreign.json()["code"], "origin_refused")
        claimed = self._post("/auth/device-links/claim", {"secret": secret})
        self.assertEqual(claimed.status_code, 200, claimed.content)
        self.assertEqual(claimed.json()["sessionKind"], "enrolment")
        self.assertIn(COOKIE, claimed.cookies)
        laptop = claimed.json()["accessToken"]
        first_passkey = next(iter(passkeys_before))
        refused = self.client.delete(f"/api/v1/me/passkeys/{first_passkey}", **self._bearer(laptop))
        self.assertEqual(refused.status_code, 403, refused.content)
        self.assertEqual(refused.json()["code"], "enrolment_only")
        self.activate(self.tenant)
        self.assertTrue(LoginEvent.objects.filter(user=self.admin, tenant=self.tenant, event="signin", method="device_link").exists())

        # Registering its own passkey gives the new device a full session in the same bank.
        tenancy.clear_tenant()
        registered = self._register(laptop, SoftwareAuthenticator())
        self.assertEqual(registered.status_code, 201, registered.content)
        full = registered.json()["accessToken"]
        me = self.client.get("/api/v1/me", **self._bearer(full))
        self.assertEqual(me.status_code, 200, me.content)
        self.assertEqual(me.json()["user"]["id"], str(self.admin.id))
        self.assertEqual(me.json()["tenant"]["id"], str(self.tenant.id))
        self.assertNotEqual(self.client.get("/api/v1/me", **self._bearer(laptop)).status_code, 200)

        # The secret works once, the first passkey is still there, and the phone stays signed in.
        self.assertEqual(self._post("/auth/device-links/claim", {"secret": secret}).status_code, 410)
        live = set(WebAuthnCredential.objects.filter(user=self.admin, retired_at__isnull=True).values_list("id", flat=True))
        self.assertTrue(passkeys_before < live)
        self.assertEqual(self.client.get("/api/v1/me", **self._bearer(phone)).status_code, 200)

        # A code or a secret past its window is refused, and so is a secret nobody issued.
        late = self._post("/auth/device-links")
        with self._later(minutes=settings.DEVICE_LINK_TTL_MINUTES, seconds=1):
            self.assertEqual(self.client.get("/api/v1/auth/device-links/status", HTTP_X_DEVICE_LINK_SECRET=late.json()["secret"]).status_code, 410)
            gone = self._post("/me/device-links/approve", {"code": late.json()["code"]}, **sign_in(self.second_admin, tenant=self.tenant, step_up=True))
            self.assertEqual(gone.status_code, 410, gone.content)
        self.assertEqual(self._post("/auth/device-links/claim", {"secret": "no-such-secret"}).status_code, 410)

    def test_id_s41(self) -> None:
        """ID-S41

        With the single-role setting on, a bank has one role to give and it holds every tenant permission (ID-09, D-136).
        Operations: listRoles, getMe, updateMember.
        """
        reader = factories.member(self.tenant, roles=("reader",)).user
        member_url = f"/api/v1/tenant/members/{reader.id}"
        with override_settings(TENANT_SINGLE_ROLE=True):
            self.activate(self.tenant)
            roles_logic.ensure_system_roles(self.tenant)
            headers = sign_in(self.admin, tenant=self.tenant, step_up=True)
            listed = self.client.get("/api/v1/tenant/roles", **headers).json()
            self.assertEqual([(role["key"], role["active"]) for role in listed], [("admin", True)])
            me = self.client.get("/api/v1/me", **headers).json()
            self.assertEqual(sorted(me["permissions"]), sorted(perms.TENANT_PERMISSIONS))
            self.assertTrue(perms.PLATFORM_PERMISSIONS.isdisjoint(me["permissions"]))
            # A retired role cannot be given, and its holder keeps its grants until moved.
            refused = self.client.patch(member_url, data={"roleKeys": ["reader"]}, content_type="application/json", **headers)
            self.assertEqual(refused.status_code, 422, refused.content)
            self.assertEqual(refused.json()["code"], "unknown_key")
            held = self.client.get("/api/v1/me", **sign_in(reader, tenant=self.tenant)).json()
            self.assertEqual(sorted(held["permissions"]), sorted(perms.SYSTEM_ROLES["reader"]))
            moved = self.client.patch(member_url, data={"roleKeys": ["admin"]}, content_type="application/json", **headers)
            self.assertEqual(moved.status_code, 200, moved.content)
            widened = self.client.get("/api/v1/me", **sign_in(reader, tenant=self.tenant)).json()
            self.assertEqual(sorted(widened["permissions"]), sorted(perms.TENANT_PERMISSIONS))
        # Off again, the next seed run restores the matrix and the six roles.
        self.activate(self.tenant)
        roles_logic.ensure_system_roles(self.tenant)
        restored = self.client.get("/api/v1/tenant/roles", **sign_in(self.admin, tenant=self.tenant)).json()
        self.assertEqual([role["key"] for role in restored], [key for key in perms.SYSTEM_ROLES if key not in roles_logic.PLATFORM_ROLE_LABELS])
        self.assertEqual(sorted(next(role for role in restored if role["key"] == "admin")["permissions"]), sorted(perms.SYSTEM_ROLES["admin"]))

    @skip("pending: ID-S42 (SEB edition, not built in Django; an xUnit test of the same ID in backend-dotnet proves it)")
    def test_id_s42(self) -> None:
        """ID-S42

        The first sign-in creates the member and sets their roles from Entra ID, with an audit row (ID-01, ID-02, ID-03, ID-09, ID-11, ID-12).
        """

    @skip("pending: ID-S43 (SEB edition, not built in Django; an xUnit test of the same ID in backend-dotnet proves it)")
    def test_id_s43(self) -> None:
        """ID-S43

        A person with no role is sent back with no_access and holds no session (ID-01, ID-09, ID-11).
        """

    @skip("pending: ID-S44 (SEB edition, not built in Django; an xUnit test of the same ID in backend-dotnet proves it)")
    def test_id_s44(self) -> None:
        """ID-S44

        A token from another Entra tenant is refused (ID-02, ID-03, ID-12).
        """

    @skip("pending: ID-S45 (SEB edition, not built in Django; an xUnit test of the same ID in backend-dotnet proves it)")
    def test_id_s45(self) -> None:
        """ID-S45

        A removed or deactivated person cannot sign in (ID-09, ID-11, ID-12).
        """

    @skip("pending: ID-S46 (SEB edition, not built in Django; an xUnit test of the same ID in backend-dotnet proves it)")
    def test_id_s46(self) -> None:
        """ID-S46

        A step-up opens the window only for a fresh sign-in under the authentication context by the same person (ID-06, ID-11).
        """

    @skip("pending: ID-S47 (SEB edition, not built in Django; an xUnit test of the same ID in backend-dotnet proves it)")
    def test_id_s47(self) -> None:
        """ID-S47

        A session ends at the idle limit and at the absolute limit (ID-04, ID-08).
        """

    @skip("pending: ID-S48 (SEB edition, not built in Django; an xUnit test of the same ID in backend-dotnet proves it)")
    def test_id_s48(self) -> None:
        """ID-S48

        A person lists and revokes their own sessions (ID-04, ID-11).
        """

    @skip("pending: ID-S49 (SEB edition, not built in Django; an xUnit test of the same ID in backend-dotnet proves it)")
    def test_id_s49(self) -> None:
        """ID-S49

        Sign-out ends the session (ID-04).
        """

    @skip("pending: ID-S50 (SEB edition, not built in Django; an xUnit test of the same ID in backend-dotnet proves it)")
    def test_id_s50(self) -> None:
        """ID-S50

        A machine principal's Google token maps to its scopes and a revoked principal is refused (ID-10).
        """

    @skip("pending: ID-S51 (SEB edition, not built in Django; an xUnit test of the same ID in backend-dotnet proves it)")
    def test_id_s51(self) -> None:
        """ID-S51

        A person's bearer token reads only and never steps up (ID-06, ACC-03).
        """

    def test_acc_s3(self) -> None:
        """ACC-S3

        A service key acts as the entry and a personal token acts as the person (ACC-03).
        """
        entry = factories.agent_access_entry(self.tenant)
        officer = factories.member(
            self.tenant, roles=("compliance_officer",), user_row=factories.user(email="elsa@bank.example", name="Elsa Hansson")
        ).user
        reads = [perms.SCOPE_LIBRARY_READ]

        # An admin issues a service key for the entry with a step-up; its reads name the entry.
        issued = self._post(
            f"/agent-access/{entry.id}/keys", {"name": "Order router CI", "scopes": reads}, **sign_in(self.admin, tenant=self.tenant, step_up=True)
        )
        self.assertEqual(issued.status_code, 201, issued.content)
        service = issued.json()
        self.assertEqual(self.client.get("/api/v1/obligations", HTTP_X_API_KEY=service["plainKey"]).status_code, 200)
        (service_call,) = self._calls(service["id"])
        self.assertEqual((service_call.agent_access_id, service_call.acting_user_id), (entry.id, None))
        service_principal = api_keys_logic.resolve_api_key(service["plainKey"])
        assert service_principal is not None
        self.assertEqual((service_principal.agent_access_id, service_principal.acting_user_id), (entry.id, None))

        # The member mints a token with a fresh assertion: shown once, expiring, acting as them.
        minted = self._mint_token(officer, self._token_body(reads))
        self.assertEqual(minted.status_code, 201, minted.content)
        token = minted.json()
        self.assertIsNotNone(token["expiresAt"])
        self.activate(self.tenant)
        self.assertNotEqual(ApiKey.objects.get(pk=token["id"]).key_hash, token["plainKey"])
        listed = self.client.get("/api/v1/me/tokens", **sign_in(officer, tenant=self.tenant)).json()["items"]
        self.assertNotIn("plainKey", listed[0], "shown once")
        self.assertEqual(self.client.get("/api/v1/obligations", HTTP_X_API_KEY=token["plainKey"]).status_code, 200)
        (token_call,) = self._calls(token["id"])
        self.assertEqual(token_call.acting_user_id, officer.id)
        token_principal = api_keys_logic.resolve_api_key(token["plainKey"])
        assert token_principal is not None
        self.assertEqual((token_principal.acting_user_id, token_principal.acting_user_label), (officer.id, officer.name))

        # Its effective permissions are the member's intersected with its scopes: the member
        # reads the dates coming up in their own session, the token given library:read alone does not.
        self.assertEqual(self.client.get("/api/v1/upcoming", **sign_in(officer, tenant=self.tenant)).status_code, 200)
        beyond_scope = self.client.get("/api/v1/upcoming", HTTP_X_API_KEY=token["plainKey"])
        self.assertEqual((beyond_scope.status_code, beyond_scope.json()["requiredPermission"]), (403, perms.SCOPE_UPCOMING_READ))
        # A read the member cannot make themselves cannot be put on their token either.
        self.activate(self.tenant)
        narrow = TenantRole.objects.create(tenant=self.tenant, key="tokens-library-only", permissions=[perms.LIBRARY_READ, perms.TOKENS_CREATE])
        narrow_member = factories.member(self.tenant, roles=(narrow.key,)).user
        beyond = self._mint_token(narrow_member, self._token_body([perms.SCOPE_SEARCH_READ]))
        self.assertEqual((beyond.status_code, beyond.json()["code"]), (422, "scope_not_held"))

        # A member without tokens.create cannot mint one.
        reader = factories.member(self.tenant, roles=("reader",)).user
        refused = self._mint_token(reader, self._token_body(reads))
        self.assertEqual((refused.status_code, refused.json()["code"]), (403, "permission_denied"))

        # Each use is in the security log with its own method, beside sign-ins and key use.
        self.activate(self.tenant)
        used = {
            (row.event, row.method)
            for row in LoginEvent.objects.filter(api_key_id__in=[service["id"], token["id"]], event__in=["key_used", "token_used"])
        }
        self.assertEqual(
            used,
            {(LoginEventKind.KEY_USED.value, LoginMethod.API_KEY.value), (LoginEventKind.TOKEN_USED.value, LoginMethod.PERSONAL_TOKEN.value)},
        )
        self.assertTrue(LoginEvent.objects.filter(api_key_id=token["id"], event=LoginEventKind.TOKEN_CREATED.value).exists())

        # The admin sees both with their kind and the entry or person behind each, and revokes the token.
        keys = {item["id"]: item for item in self.client.get("/api/v1/tenant/api-keys", **sign_in(self.admin, tenant=self.tenant)).json()["items"]}
        self.assertEqual((keys[service["id"]]["kind"], keys[service["id"]]["agentAccess"]["id"], keys[service["id"]]["person"]), ("service", str(entry.id), None))
        self.assertEqual((keys[token["id"]]["kind"], keys[token["id"]]["person"]["id"]), ("personal", str(officer.id)))
        revoked = self.client.delete(f"/api/v1/tenant/api-keys/{token['id']}", **sign_in(self.admin, tenant=self.tenant))
        self.assertEqual(revoked.status_code, 204, revoked.content)
        self.assertEqual(self.client.get("/api/v1/obligations", HTTP_X_API_KEY=token["plainKey"]).status_code, 401)
        self.activate(self.tenant)
        self.assertTrue(
            LoginEvent.objects.filter(api_key_id=token["id"], event=LoginEventKind.TOKEN_REVOKED.value, method=LoginMethod.PERSONAL_TOKEN.value).exists()
        )

    def test_acc_s9(self) -> None:
        """ACC-S9

        A personal token can never step up and dies with the person (ACC-03, AC-ACC3).
        """
        from apps.shared.permissions import step_up_of

        officer = factories.member(self.tenant, roles=("compliance_officer",)).user
        token = factories.personal_token(self.tenant, officer, scopes=sorted(perms.AGENT_ACCESS_SCOPES), entry=factories.agent_access_entry(self.tenant))

        # Every route carrying @requires_step_up answers 403 step_up_required.
        step_up_routes = [op for op in iter_operations(api) if step_up_of(op.view_func)]
        self.assertIn(("POST", "/me/tokens"), {(op.method, op.path) for op in step_up_routes})
        wrong = []
        for op in step_up_routes:
            url = "/api/v1" + re.sub(r"\{[^}]+\}", lambda _: "00000000-0000-4000-8000-000000000001", op.path)
            response = self.client.generic(op.method, url, data="{}", content_type="application/json", HTTP_X_API_KEY=token.plain_key)
            if response.status_code != 403 or response.json().get("code") != "step_up_required":
                wrong.append(f"{op.method} {op.path}: {response.status_code}")
        self.assertEqual(wrong, [])
        # And there is no route by which it could obtain an assertion.
        for path in ("/auth/step-up/options", "/auth/step-up/verify", "/auth/refresh"):
            with self.subTest(path):
                response = self._post(path, {}, HTTP_X_API_KEY=token.plain_key)
                self.assertIn(response.status_code, (401, 403), response.content)

        # It dies with the person, on the next request.
        def reads(credential: Any) -> int:
            return int(self.client.get("/api/v1/obligations", HTTP_X_API_KEY=credential.plain_key).status_code)

        self.activate(self.tenant)
        library_only = TenantRole.objects.create(tenant=self.tenant, key="acc-s9-library-only", permissions=[perms.LIBRARY_READ])
        endings = {
            "deactivated": lambda person: User.objects.filter(pk=person.id).update(status=UserStatus.DEACTIVATED.value, deactivated_at=timezone.now()),
            "membership ended": lambda person: Membership.objects.filter(tenant=self.tenant, user=person).update(deactivated_at=timezone.now()),
            "permission lost": lambda person: Membership.objects.get(tenant=self.tenant, user=person).roles.set(
                [library_only], through_defaults={"tenant": self.tenant}
            ),
        }
        for name, end in endings.items():
            with self.subTest(name):
                person = factories.member(self.tenant, roles=("compliance_officer",)).user
                credential = factories.personal_token(self.tenant, person, scopes=[perms.SCOPE_LIBRARY_READ, perms.SCOPE_SEARCH_READ])
                self.assertEqual(reads(credential), 200)
                self.activate(self.tenant)
                end(person)
                self.assertEqual(reads(credential), 401)

        # A token minted with no expiry is refused.
        body = {"name": "No expiry", "scopes": [perms.SCOPE_LIBRARY_READ]}
        refused = self._mint_token(officer, body)
        self.assertEqual(refused.status_code, 422, refused.content)
        self.activate(self.tenant)
        self.assertFalse(ApiKey.objects.filter(acts_as_user=officer, name="No expiry").exists())
