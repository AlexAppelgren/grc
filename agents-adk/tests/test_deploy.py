"""deploy.py, run as the pipeline runs it, with nothing deployed."""

import json
import re
import shutil
import subprocess
import sys
from pathlib import Path
from types import ModuleType, SimpleNamespace
from typing import Any

import pytest
from conftest import REPO, ROOT, definition_dir

import deploy

COMMIT = "0123456789abcdef0123456789abcdef01234567"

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
    """Agent Runtime's client, standing in: it records what would have been deployed. The
    question to git stands in too, because these tests deploy from a tree that is being
    worked on and from definitions outside it; the tests of commit_of ask the real one."""
    deployed: list[dict[str, Any]] = []
    monkeypatch.setattr(deploy, "commit_of", lambda repository, folder: COMMIT)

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


def test_a_deployed_agent_carries_its_commit_and_a_dry_run_asks_git_nothing(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str], platform: list[dict[str, Any]]
) -> None:
    run_deploy(tmp_path, monkeypatch, "watch-sweeper", "--allow-draft")
    newest = definition_dir("watch-sweeper").name
    assert platform[0]["labels"] == {"app": "compliance-watch", "agent": "watch-sweeper", "definition": newest, "commit": COMMIT}
    # What a label value may hold (infra/gcp/VERIFICATION.md): at most 63 characters, and
    # lowercase letters, digits, underscores and dashes only.
    assert all(re.fullmatch(r"[a-z0-9_-]{1,63}", value) for value in platform[0]["labels"].values())

    def no_git(repository: Path, folder: Path) -> str:
        raise AssertionError("a dry run deploys nothing, so it has no commit to name")

    monkeypatch.setattr(deploy, "commit_of", no_git)
    capsys.readouterr()
    run_deploy(tmp_path, monkeypatch, "watch-sweeper", "--dry-run")
    assert "commit" not in json.loads(capsys.readouterr().out)["config"]["labels"]


def git(repo: Path, *args: str) -> str:
    """git, asked by the test itself, with an identity so that it can commit anywhere."""
    program = shutil.which("git")
    assert program, "these tests need git"
    identity = ["-c", "user.name=test", "-c", "user.email=test@cw.invalid", "-c", "commit.gpgsign=false"]
    done = subprocess.run([program, "-C", str(repo), *identity, *args], check=True, capture_output=True, text=True)  # noqa: S603
    return done.stdout.strip()


@pytest.fixture
def repository(tmp_path: Path) -> Path:
    """A repository with one commit: an agent's module and a definition."""
    repo = tmp_path / "repo"
    for file in ("agents-adk/cw_agents/tools.py", "backend/agents/watch-sweeper/v1/definition.yaml", "docs/notes.md"):
        (repo / file).parent.mkdir(parents=True, exist_ok=True)
        (repo / file).write_text("as committed\n", encoding="utf-8")
    git(repo, "init", "--quiet")
    git(repo, "add", ".")
    git(repo, "commit", "--quiet", "--no-verify", "-m", "one")
    return repo


def test_a_clean_tree_is_deployed_as_its_commit(repository: Path) -> None:
    commit = deploy.commit_of(repository, repository / "backend/agents/watch-sweeper/v1")
    assert commit == git(repository, "rev-parse", "HEAD") and re.fullmatch(r"[0-9a-f]{40}", commit)
    # A file that is not among what is deployed does not stop the deploy.
    (repository / "docs/notes.md").write_text("being written\n", encoding="utf-8")
    assert deploy.commit_of(repository, repository / "backend/agents/watch-sweeper/v1") == commit


@pytest.mark.parametrize(
    "file",
    [
        "agents-adk/cw_agents/tools.py",  # a module of the agents, changed
        "backend/agents/watch-sweeper/v1/definition.yaml",  # the definition, changed
        "agents-adk/cw_agents/extra.py",  # a module git does not know, which would be deployed all the same
        "backend/agents/watch-sweeper/v2/definition.yaml",  # a definition nobody committed
    ],
)
def test_a_tree_that_is_not_its_commit_is_not_deployed(repository: Path, file: str) -> None:
    (repository / file).parent.mkdir(parents=True, exist_ok=True)
    (repository / file).write_text("not committed\n", encoding="utf-8")
    with pytest.raises(SystemExit, match=rf"working tree differs from the commit(.|\n)*{re.escape(file)}"):
        deploy.commit_of(repository, repository / "backend/agents/watch-sweeper/v1")


def test_a_definition_from_outside_the_repository_is_not_deployed(repository: Path, tmp_path: Path) -> None:
    with pytest.raises(SystemExit, match="is not under backend/agents of this repository"):
        deploy.commit_of(repository, with_status(tmp_path, "active"))


def test_a_deploy_asks_git_about_this_repository_and_the_definition_it_builds(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, platform: list[dict[str, Any]]
) -> None:
    asked: list[tuple[Path, Path]] = []
    monkeypatch.setattr(deploy, "commit_of", lambda repository, folder: asked.append((repository, folder)) or COMMIT)
    run_deploy(tmp_path, monkeypatch, "watch-sweeper", "--allow-draft")
    assert asked == [(REPO, definition_dir("watch-sweeper"))]


def pins(file: str) -> dict[str, str]:
    """name => version of every pin in a requirements file, hashes and comments left out."""
    return {name: version for name, (version, _) in deploy._pins(ROOT / file).items()}


def test_the_locks_pin_what_the_requirements_name() -> None:
    """A pin moved in a requirements file fails here until both locks are compiled again (README.md)."""
    named, locked, dev = pins("requirements.txt"), pins("requirements-lock.txt"), pins("requirements-dev-lock.txt")
    lines = (ROOT / "requirements.txt").read_text(encoding="utf-8").splitlines()
    assert len(named) == len([line for line in lines if line.strip() and not line.startswith("#")])  # every line is a pin
    assert named.items() <= locked.items()
    assert locked.items() <= dev.items()
    assert pins("requirements-dev.txt").items() <= dev.items() and {"pytest", "ruff"} <= set(dev)
    for file in ("requirements-lock.txt", "requirements-dev-lock.txt"):
        entries = re.split(r"\n(?=\S)", (ROOT / file).read_text(encoding="utf-8"))
        unhashed = [e.splitlines()[0] for e in entries if "==" in e.splitlines()[0] and "--hash=sha256:" not in e]
        assert unhashed == [], f"{file}: pip installs a lock with --require-hashes only when every line has a hash"


def test_the_agent_is_deployed_with_every_package_pinned() -> None:
    lines = deploy.requirements()
    assert lines[0] == "google-cloud-aiplatform[agent_engines,adk]==2.12.0"  # the extras, as requirements.txt names them
    locked = pins("requirements-lock.txt")
    names = [re.sub(r"[-_.]+", "-", re.match(r"[A-Za-z0-9._-]+", line)[0]).lower() for line in lines]
    assert sorted(names) == sorted(locked) and len(set(names)) == len(names)
    assert all(re.fullmatch(r"[A-Za-z0-9._-]+(\[[a-z_,]+\])?==[0-9][^\s;]*( ; .+)?", line) for line in lines), lines
    assert not any("--hash" in line or "\\" in line for line in lines)


def test_a_lock_that_was_not_compiled_again_stops_the_deploy(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    for file in ("requirements.txt", "requirements-lock.txt"):
        shutil.copy(ROOT / file, tmp_path / file)
    moved = (tmp_path / "requirements.txt").read_text(encoding="utf-8").replace("httpx==0.29.0", "httpx==0.29.1")
    (tmp_path / "requirements.txt").write_text(moved, encoding="utf-8")
    monkeypatch.setattr(deploy, "HERE", tmp_path)
    with pytest.raises(SystemExit, match=r"does not pin what requirements.txt names \(httpx\)"):
        deploy.requirements()
