"""deploy.py, run as the pipeline runs it, with nothing deployed."""

import json
import sys
from pathlib import Path
from typing import Any

import pytest

import deploy

# The settings the workflow's dry run uses (.github/workflows/dotnet.yml).
SETTINGS = {
    "project": "ci",
    "region": "europe-west4",
    "model": "gemini-2.5-pro",
    "model_location": "eu",
    "api_base_url": "https://cw.invalid/api/v1",
    "machine_audience": "https://cw.invalid/api",
    "network_attachment": "n",
    "dns_domain": "cw.invalid.",
    "vpc_network": "cw-vpc",
    "staging_bucket": "gs://ci",
    "service_accounts": {"watch-sweeper": "a", "library-confirmer": "b", "scope-researcher": "c"},
}


def run_deploy(tmp_path: Path, monkeypatch: pytest.MonkeyPatch, *args: str, **settings: Any) -> None:
    file = tmp_path / "agent-deploy.json"
    file.write_text(json.dumps({**SETTINGS, **settings}), encoding="utf-8")
    monkeypatch.setattr(sys, "argv", ["deploy.py", *args, "--settings", str(file)])
    deploy.main()


def test_the_runners_limits_reach_the_deployed_agent(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]
) -> None:
    run_deploy(tmp_path, monkeypatch, "watch-sweeper", "--dry-run", runner_env={"CW_RUN_MAX_SECONDS": 3600})
    env = json.loads(capsys.readouterr().out)["config"]["env_vars"]
    assert env["CW_RUN_MAX_SECONDS"] == "3600" and env["CW_API_BASE_URL"] == "https://cw.invalid/api/v1"


@pytest.mark.parametrize(
    ("runner_env", "why"),
    [
        ({"CW_RUN_MAX_SECONDS": 0}, "CW_RUN_MAX_SECONDS must be between"),
        ({"CW_API_BASE_URL": "https://elsewhere.example/api/v1"}, "not CW_API_BASE_URL"),
        ({"CW_CA_PEM": "-----BEGIN CERTIFICATE-----"}, "not CW_CA_PEM"),
        ({"GOOGLE_CLOUD_AGENT_ENGINE_ENABLE_TELEMETRY": "true"}, "not GOOGLE_CLOUD_AGENT_ENGINE_ENABLE_TELEMETRY"),
    ],
)
def test_a_limit_out_of_bounds_or_a_setting_that_is_not_a_limit_stops_the_deploy(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, runner_env: dict[str, Any], why: str
) -> None:
    with pytest.raises((SystemExit, RuntimeError), match=why):
        run_deploy(tmp_path, monkeypatch, "watch-sweeper", "--dry-run", runner_env=runner_env)
