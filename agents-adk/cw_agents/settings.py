"""What an agent reads from its environment on Agent Runtime. deploy.py sets every value."""

import os
from dataclasses import dataclass


def _hosts(raw: str) -> tuple[str, ...]:
    return tuple(h.strip().lower().rstrip(".") for h in raw.split(",") if h.strip())


@dataclass(frozen=True)
class Settings:
    api_base_url: str  # the agent API behind SEB's internal load balancer, ending in /api/v1
    machine_audience: str  # the audience the API checks on a Google ID token
    egress_proxy_url: str  # the Secure Web Proxy every outside fetch goes through
    fetch_allowed_hosts: tuple[str, ...]  # the regulator hosts an agent may fetch from
    ca_pem: str  # the CA that signed the internal load balancer's certificate, if not public
    fetch_max_bytes: int
    fetch_max_chars: int  # how much page text one fetch hands to the model
    http_timeout_seconds: float

    @classmethod
    def from_env(cls) -> "Settings":
        missing = [k for k in ("CW_API_BASE_URL", "MACHINE_AUDIENCE", "CW_EGRESS_PROXY_URL") if not os.environ.get(k)]
        if missing:
            raise RuntimeError(f"missing environment: {', '.join(missing)}")
        base = os.environ["CW_API_BASE_URL"].rstrip("/")
        if not base.startswith("https://"):
            raise RuntimeError("CW_API_BASE_URL must be https")
        return cls(
            api_base_url=base,
            machine_audience=os.environ["MACHINE_AUDIENCE"],
            egress_proxy_url=os.environ["CW_EGRESS_PROXY_URL"],
            fetch_allowed_hosts=_hosts(os.environ.get("CW_FETCH_ALLOWED_HOSTS", "")),
            ca_pem=os.environ.get("CW_CA_PEM", ""),
            fetch_max_bytes=int(os.environ.get("CW_FETCH_MAX_BYTES", "10000000")),
            fetch_max_chars=int(os.environ.get("CW_FETCH_MAX_CHARS", "40000")),
            http_timeout_seconds=float(os.environ.get("CW_HTTP_TIMEOUT_SECONDS", "30")),
        )
