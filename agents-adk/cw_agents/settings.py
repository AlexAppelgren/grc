"""What an agent reads from its environment on Agent Runtime. deploy.py sets every value."""

import os
from collections.abc import Mapping
from dataclasses import dataclass

# The limits a deploy may set through the settings file's `runner_env` (deploy.py). Each has
# a default and bounds below.
LIMITS = (
    "CW_HTTP_TIMEOUT_SECONDS",
    "CW_FETCH_WAIT_SECONDS",
    "CW_RUN_MESSAGE_MAX_CHARS",
    "CW_RUN_MAX_SECONDS",
    "CW_MODEL_CALL_LOG_ATTEMPTS",
    "CW_PRICE_INPUT_MINOR_PER_MTOK",
    "CW_PRICE_OUTPUT_MINOR_PER_MTOK",
)


@dataclass(frozen=True)
class Settings:
    api_base_url: str  # the agent API behind SEB's internal load balancer, ending in /api/v1
    machine_audience: str  # the audience the API checks on a Google ID token
    ca_pem: str  # the CA that signed the internal load balancer's certificate, if not public
    http_timeout_seconds: float
    fetch_wait_seconds: float  # how long the fetch tool waits for the app's source gateway to end one fetch
    run_message_max_chars: int  # the longest start message a run takes; the app's holds at most one fetched page
    run_max_seconds: float  # the longest a run may take, start to end; keep it under the app's AGENT_RUN_MAX_MINUTES
    model_call_log_attempts: int  # how often the log row of one model call is sent before the run stops
    # What a million tokens cost in euro cents, as the app's LLM_PRICE_INPUT_MINOR_PER_MTOK and
    # LLM_PRICE_OUTPUT_MINOR_PER_MTOK say it: the agent reports each call's cost from these.
    price_input_minor_per_mtok: int
    price_output_minor_per_mtok: int

    @classmethod
    def from_env(cls, env: Mapping[str, str] | None = None) -> "Settings":
        env = os.environ if env is None else env
        missing = [k for k in ("CW_API_BASE_URL", "MACHINE_AUDIENCE") if not env.get(k)]
        if missing:
            raise RuntimeError(f"missing environment: {', '.join(missing)}")
        base = env["CW_API_BASE_URL"].rstrip("/")
        if not base.startswith("https://"):
            raise RuntimeError("CW_API_BASE_URL must be https")

        def number(name: str, default: str, low: float, high: float) -> float:
            value = float(env.get(name, default))
            if not low <= value <= high:
                raise RuntimeError(f"{name} must be between {low:g} and {high:g}")
            return value

        return cls(
            api_base_url=base,
            machine_audience=env["MACHINE_AUDIENCE"],
            ca_pem=env.get("CW_CA_PEM", ""),
            http_timeout_seconds=number("CW_HTTP_TIMEOUT_SECONDS", "30", 1, 300),
            fetch_wait_seconds=number("CW_FETCH_WAIT_SECONDS", "120", 1, 900),
            run_message_max_chars=int(number("CW_RUN_MESSAGE_MAX_CHARS", "2000000", 1000, 20_000_000)),
            run_max_seconds=number("CW_RUN_MAX_SECONDS", "10800", 1, 86_400),
            model_call_log_attempts=int(number("CW_MODEL_CALL_LOG_ATTEMPTS", "3", 1, 10)),
            price_input_minor_per_mtok=int(number("CW_PRICE_INPUT_MINOR_PER_MTOK", "400", 0, 1_000_000_000)),
            price_output_minor_per_mtok=int(number("CW_PRICE_OUTPUT_MINOR_PER_MTOK", "2000", 0, 1_000_000_000)),
        )
