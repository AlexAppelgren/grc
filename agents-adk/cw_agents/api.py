"""The agent API client. Signs every call with the agent's own Google ID token: no key,
no shared secret. The API maps the token's service account to one machine principal and
its scopes, so what this client can reach is decided there, not here."""

import asyncio
import json
import ssl
import time
import uuid
from collections.abc import Callable
from typing import Any

import httpx

from .settings import Settings

# Codes after which the run cannot go on: the server closed it or its budget is spent.
STOP_CODES = frozenset({"run_finished", "run_not_open", "run_budget_exhausted"})


class ApiError(Exception):
    def __init__(self, status: int, code: str, detail: str) -> None:
        super().__init__(f"{status} {code}: {detail}")
        self.status, self.code, self.detail = status, code, detail

    def for_model(self) -> dict[str, Any]:
        return {"error": {"status": self.status, "code": self.code, "detail": self.detail[:2000]}}


class RunStopped(Exception):
    """The server says the run is over; the agent stops and does not retry."""


def google_id_token(audience: str) -> str:
    """An ID token for this agent's own service account, with its email claim.

    Agent Runtime gives the agent its service account through application default
    credentials. The metadata server path is tried first; where it does not serve identity
    tokens, the IAM Credentials API signs one for the same account (the account holds
    roles/iam.serviceAccountOpenIdTokenCreator on itself only, see infra/gcp/iam.tf)."""
    import google.auth
    import google.auth.exceptions
    from google.auth.transport.requests import AuthorizedSession, Request
    from google.oauth2 import id_token

    try:
        return id_token.fetch_id_token(Request(), audience)
    except google.auth.exceptions.DefaultCredentialsError:
        credentials, _ = google.auth.default(scopes=["https://www.googleapis.com/auth/cloud-platform"])
        email = getattr(credentials, "service_account_email", "")
        if not email or email == "default":
            credentials.refresh(Request())
            email = credentials.service_account_email
        response = AuthorizedSession(credentials).post(
            f"https://iamcredentials.googleapis.com/v1/projects/-/serviceAccounts/{email}:generateIdToken",
            json={"audience": audience, "includeEmail": True},
            timeout=30,
        )
        response.raise_for_status()
        return str(response.json()["token"])


class MachineApi:
    def __init__(
        self,
        settings: Settings,
        *,
        token_source: Callable[[str], str] = google_id_token,
        transport: httpx.AsyncBaseTransport | None = None,
    ) -> None:
        self._settings = settings
        self._token_source = token_source
        self._token = ""
        self._token_at = 0.0
        verify: ssl.SSLContext | bool = True
        if settings.ca_pem:
            verify = ssl.create_default_context(cadata=settings.ca_pem)
        # trust_env=False: the API is reached privately, and nothing about the route or the
        # trusted certificates is taken from the environment.
        self._client = httpx.AsyncClient(
            base_url=settings.api_base_url,
            verify=verify,
            trust_env=False,
            timeout=settings.http_timeout_seconds,
            transport=transport,
        )

    async def _bearer(self) -> str:
        # Google ID tokens live an hour; renew well before that.
        if not self._token or time.monotonic() - self._token_at > 45 * 60:
            self._token = await asyncio.to_thread(self._token_source, self._settings.machine_audience)
            self._token_at = time.monotonic()
        return self._token

    async def call(
        self,
        method: str,
        path: str,
        *,
        params: dict[str, Any] | None = None,
        body: dict[str, Any] | None = None,
        idempotency_key: str | None = None,
    ) -> Any:
        headers = {"Authorization": f"Bearer {await self._bearer()}"}
        if idempotency_key is not None:
            headers["Idempotency-Key"] = idempotency_key or str(uuid.uuid4())
        clean = {k: v for k, v in (params or {}).items() if v is not None}
        response = await self._client.request(method, path, params=clean, json=body, headers=headers)
        if response.status_code >= 400:
            code, detail = "http_error", response.reason_phrase
            try:
                problem = response.json()
                code, detail = str(problem.get("code", code)), str(problem.get("detail", detail))
            except (json.JSONDecodeError, AttributeError):
                pass
            error = ApiError(response.status_code, code, detail)
            if code in STOP_CODES:
                raise RunStopped(str(error)) from error
            raise error
        if response.status_code == 204 or not response.content:
            return None
        return response.json()

    async def aclose(self) -> None:
        await self._client.aclose()
