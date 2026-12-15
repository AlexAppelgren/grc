"""What an agent reads from its environment on Agent Runtime. deploy.py sets every value."""

import os
from dataclasses import dataclass


@dataclass(frozen=True)
class Settings:
    api_base_url: str  # the agent API behind SEB's internal load balancer, ending in /api/v1
    machine_audience: str  # the audience the API checks on a Google ID token
    ca_pem: str  # the CA that signed the internal load balancer's certificate, if not public
    http_timeout_seconds: float
    fetch_wait_seconds: float  # how long the fetch tool waits for the app's source gateway to end one fetch
    run_message_max_chars: int  # the longest start message a run takes; the app's holds at most one fetched page

    @classmethod
    def from_env(cls) -> "Settings":
        missing = [k for k in ("CW_API_BASE_URL", "MACHINE_AUDIENCE") if not os.environ.get(k)]
        if missing:
            raise RuntimeError(f"missing environment: {', '.join(missing)}")
        base = os.environ["CW_API_BASE_URL"].rstrip("/")
        if not base.startswith("https://"):
            raise RuntimeError("CW_API_BASE_URL must be https")
        wait = float(os.environ.get("CW_FETCH_WAIT_SECONDS", "120"))
        if not 1 <= wait <= 900:
            raise RuntimeError("CW_FETCH_WAIT_SECONDS must be between 1 and 900")
        message = int(os.environ.get("CW_RUN_MESSAGE_MAX_CHARS", "2000000"))
        if not 1000 <= message <= 20_000_000:
            raise RuntimeError("CW_RUN_MESSAGE_MAX_CHARS must be between 1000 and 20000000")
        return cls(
            api_base_url=base,
            machine_audience=os.environ["MACHINE_AUDIENCE"],
            ca_pem=os.environ.get("CW_CA_PEM", ""),
            http_timeout_seconds=float(os.environ.get("CW_HTTP_TIMEOUT_SECONDS", "30")),
            fetch_wait_seconds=wait,
            run_message_max_chars=message,
        )
