"""deploy.py, run as the pipeline runs it, with nothing deployed."""

import json
import shutil
import sys
from pathlib import Path
from types import ModuleType, SimpleNamespace
from typing import Any

import pytest
from conftest import definition_dir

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


@pytest.fixture
def platform(monkeypatch: pytest.MonkeyPatch) -> list[dict[str, Any]]:
    """Agent Runtime's client, standing in: it records what would have been deployed."""
    deployed: list[dict[str, Any]] = []

    def create(agent: Any, config: dict[str, Any]) -> Any:
        deployed.append(config)
        return SimpleNamespace(api_resource=SimpleNamespace(name="projects/ci/locations/europe-west4/reasoningEngines/1"))

    vertexai = ModuleType("vertexai")
    vertexai.init = lambda **_: None
    vertexai.Client = lambda **_: SimpleNamespace(agent_engines=SimpleNamespace(create=create))
    engines = ModuleType("vertexai.agent_engines")
    engines.AdkApp = lambda **_: object()
    monkeypatch.setitem(sys.modules, "vertexai", vertexai)
    monkeypatch.setitem(sys.modules, "vertexai.agent_engines", engines)
    return deployed


def with_status(tmp_path: Path, status: str) -> Path:
    """The newest sweeper definition, copied, with this status."""
    folder = shutil.copytree(definition_dir("watch-sweeper"), tmp_path / "v9")
    spec = (folder / "definition.yaml").read_text(encoding="utf-8")
    assert "\nstatus: draft" in spec
    (folder / "definition.yaml").write_text(spec.replace("\nstatus: draft", f"\nstatus: {status}", 1), encoding="utf-8")
    return folder


@pytest.mark.parametrize("agent", sorted(deploy.PACKAGES))
def test_the_dry_run_builds_every_agents_newest_definition_and_says_what_it_is(
    tmp_path: Path,
    monkeypatch: pytest.MonkeyPatch,
    capsys: pytest.CaptureFixture[str],
    platform: list[dict[str, Any]],
    agent: str,
) -> None:
    """As the workflow runs it: no flag for a draft, nothing deployed."""
    run_deploy(tmp_path, monkeypatch, agent, "--dry-run")
    said = capsys.readouterr()
    newest = definition_dir(agent)
    shown = json.loads(said.out)
    assert (shown["version"], shown["status"]) == (int(newest.name[1:]), "draft")
    assert said.err == f"{agent} version {newest.name[1:]}, status draft\n"
    assert platform == []


def test_a_draft_is_not_deployed_by_accident(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str], platform: list[dict[str, Any]]
) -> None:
    with pytest.raises(SystemExit, match="is draft, not active, and is not deployed; --allow-draft"):
        run_deploy(tmp_path, monkeypatch, "watch-sweeper")
    assert platform == [] and "status draft" in capsys.readouterr().err


def test_a_draft_is_deployed_when_asked_for_and_the_status_is_printed(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str], platform: list[dict[str, Any]]
) -> None:
    run_deploy(tmp_path, monkeypatch, "watch-sweeper", "--allow-draft")
    said = capsys.readouterr()
    assert len(platform) == 1 and said.out == "projects/ci/locations/europe-west4/reasoningEngines/1\n"
    assert "status draft" in said.err


def test_an_active_definition_is_deployed_without_a_flag(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str], platform: list[dict[str, Any]]
) -> None:
    run_deploy(tmp_path, monkeypatch, "watch-sweeper", "--definition", str(with_status(tmp_path, "active")))
    assert len(platform) == 1 and "status active" in capsys.readouterr().err


def test_a_retired_definition_is_never_deployed(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, platform: list[dict[str, Any]]
) -> None:
    with pytest.raises(SystemExit, match=r"is retired, not active, and is not deployed$"):
        run_deploy(tmp_path, monkeypatch, "watch-sweeper", "--allow-draft", "--definition", str(with_status(tmp_path, "retired")))
    assert platform == []
