"""Deploy one agent definition to Agent Runtime, as its own service account.

    terraform -chdir=infra/gcp output -json agent_deploy > agent-deploy.json
    python deploy.py watch-sweeper --settings agent-deploy.json [--ca-pem seb-ca.pem]
    python deploy.py watch-sweeper --settings agent-deploy.json --update projects/.../reasoningEngines/123

Run from agents-adk/ with application default credentials of a person (or pipeline) allowed
to deploy agents and to act as the agent's service account. It reads the definition's newest
version from backend/agents/<key>/, builds the agent with that prompt and those budgets, and
prints the deployed resource name, which goes in the app's AGENT_RUNTIME_RESOURCES setting so the worker can start
runs on it. Nothing here creates a credential: the agent signs in to the API with its
service account's Google ID token.

A definition is deployed when its status is active. A draft has not been evaluated against
the model it would run on, so it is refused unless --allow-draft is given; a retired one is
always refused. --dry-run builds any of them and deploys nothing.

What is deployed is a commit, never a working tree: the deploy is refused while anything
under agents-adk/ or backend/agents/ differs from the commit that is checked out, a file
that git does not track included, and the deployed agent carries that commit as its label
`commit`. The script cannot know whether the commit passed the edition's checks: deploy
from a commit whose run of the workflow "SEB edition" is green (README.md).

The agent's packages are the ones requirements-lock.txt pins, every one of them, so the
platform's installer has nothing left to choose.
"""

import argparse
import importlib
import json
import re
import shutil
import subprocess
import sys
from pathlib import Path

from cw_agents.settings import LIMITS, Settings

HERE = Path(__file__).resolve().parent
DEFINITIONS = HERE.parent / "backend" / "agents"
PACKAGES = {"watch-sweeper": "watch_sweeper", "library-confirmer": "library_confirmer", "scope-researcher": "scope_researcher"}


def newest_version(key: str) -> Path:
    return max((DEFINITIONS / key).glob("v*"), key=lambda p: int(p.name[1:]))


_PIN = re.compile(r"^([A-Za-z0-9][A-Za-z0-9._-]*)(\[[^\]]+\])?==([^\s;\\]+)\s*(;[^\\]*)?")


def _pins(file: Path) -> dict[str, tuple[str, str]]:
    """A requirements file's pins: package name as pip compares names => (version, the line without hashes)."""
    found = {}
    for line in file.read_text(encoding="utf-8").splitlines():
        if pin := _PIN.match(line):
            name = re.sub(r"[-_.]+", "-", pin[1]).lower()
            found[name] = (pin[3], line.split("\\")[0].strip())
    return found


def requirements() -> list[str]:
    """What Agent Runtime installs: the lines of requirements.txt as written (one names the
    extras of the platform's SDK), then every other package of requirements-lock.txt at its
    pinned version, so the whole tree is the one the tests ran on. The lock must be the one
    compiled from requirements.txt, or nothing is built.

    The lock's hashes are not passed on. The platform's SDK may add a line of its own to
    this list, without a hash, and pip refuses a list in which only some lines have one
    (infra/gcp/VERIFICATION.md). The hashes guard the installs that happen here: CI and
    the pre-push script install the lock with --require-hashes."""
    named, locked = _pins(HERE / "requirements.txt"), _pins(HERE / "requirements-lock.txt")
    if stale := sorted(name for name, (version, _) in named.items() if locked.get(name, ("",))[0] != version):
        raise SystemExit(
            f"requirements-lock.txt does not pin what requirements.txt names ({', '.join(stale)}); compile it again (README.md)"
        )
    return [line for _, line in named.values()] + [line for name, (_, line) in locked.items() if name not in named]


def commit_of(repository: Path, folder: Path) -> str:
    """The commit a deploy is made from. Refuses a tree that is not that commit: a changed or
    untracked file among what is deployed (the agents' code and requirements, and the
    definitions), or a definition from outside the repository, which no commit holds."""

    program = shutil.which("git")
    if not program:
        raise SystemExit("git is not installed here, so the commit being deployed cannot be named")

    def git(*args: str) -> str:
        # Fixed questions to git about this script's own repository; nothing here comes from outside.
        return subprocess.run([program, "-C", str(repository), *args], check=True, capture_output=True, text=True).stdout  # noqa: S603

    if not folder.resolve().is_relative_to((repository / "backend" / "agents").resolve()):
        raise SystemExit(f"{folder} is not under backend/agents of this repository; such a definition is for --dry-run only")
    if changed := git("status", "--porcelain", "--untracked-files=all", "--", "agents-adk", "backend/agents").rstrip():
        raise SystemExit(f"The working tree differs from the commit; commit or remove these, then deploy:\n{changed}")
    return git("rev-parse", "HEAD").strip()


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("agent", choices=sorted(PACKAGES))
    parser.add_argument("--settings", type=Path, required=True, help="terraform output -json agent_deploy")
    parser.add_argument("--ca-pem", type=Path, help="the CA of the internal load balancer's certificate, if not public")
    parser.add_argument("--update", help="the resource name of the deployed agent to replace")
    parser.add_argument("--definition", type=Path, help="a definition folder; default: the newest version")
    parser.add_argument("--dry-run", action="store_true", help="build the agent and print the config, deploy nothing")
    parser.add_argument("--allow-draft", action="store_true", help="deploy a definition whose status is draft")
    args = parser.parse_args()

    s = json.loads(args.settings.read_text(encoding="utf-8"))
    folder = args.definition or newest_version(args.agent)
    package = PACKAGES[args.agent]
    module = importlib.import_module(f"{package}.agent")
    root = module.build(folder, model=s["model"], project=s["project"], model_location=s["model_location"])
    version, status = root.definition.version, root.definition.status
    print(f"{args.agent} version {version}, status {status}", file=sys.stderr)
    if not args.dry_run and status != "active" and not (status == "draft" and args.allow_draft):
        hint = "; --allow-draft deploys it all the same" if status == "draft" else ""
        raise SystemExit(f"{args.agent} version {version} is {status}, not active, and is not deployed{hint}")
    labels = {"app": "compliance-watch", "agent": args.agent, "definition": folder.name}
    if not args.dry_run:
        # The whole commit id: 40 lowercase hexadecimal characters, which a label value takes.
        labels["commit"] = commit_of(HERE.parent, folder)

    env = {
        "CW_API_BASE_URL": s["api_base_url"],
        "MACHINE_AUDIENCE": s["machine_audience"],
        # No traces or prompt content leave the agent for the platform's telemetry: a page
        # or a bank's text must not reach a log (CLAUDE.md section 5).
        "GOOGLE_CLOUD_AGENT_ENGINE_ENABLE_TELEMETRY": "false",
    }
    if args.ca_pem:
        env["CW_CA_PEM"] = args.ca_pem.read_text(encoding="utf-8")
    # The runner's own limits, when the settings file sets any.
    limits = {name: str(value) for name, value in s.get("runner_env", {}).items()}
    if refused := sorted(set(limits) - set(LIMITS)):
        raise SystemExit(f"runner_env sets the runner's limits only ({', '.join(LIMITS)}), not {', '.join(refused)}")
    env.update(limits)
    Settings.from_env(env)  # a value out of bounds stops the deploy, not the first run
    config = {
        "display_name": f"cw-{args.agent}-{folder.name}",
        "description": root.description,
        "service_account": s["service_accounts"][args.agent],
        "staging_bucket": s["staging_bucket"],
        "requirements": requirements(),
        "extra_packages": ["cw_agents", package],
        "env_vars": env,
        "psc_interface_config": {
            "network_attachment": s["network_attachment"],
            # The agents resolve app_host through the VPC's private zone.
            "dns_peering_configs": [
                {"domain": s["dns_domain"], "target_project": s["project"], "target_network": s["vpc_network"]}
            ],
        },
        "labels": labels,
    }
    if args.dry_run:
        shown = {**config, "env_vars": {k: ("<pem>" if k == "CW_CA_PEM" else v) for k, v in env.items()}}
        about = {"agent": root.name, "definition": str(folder), "version": version, "status": status}
        print(json.dumps({**about, "config": shown}, indent=2))
        return

    import vertexai
    from vertexai.agent_engines import AdkApp

    from cw_agents.run import in_memory_sessions

    vertexai.init(project=s["project"], location=s["region"], staging_bucket=s["staging_bucket"])
    app = AdkApp(agent=root, session_service_builder=in_memory_sessions)
    client = vertexai.Client(project=s["project"], location=s["region"])
    if args.update:
        deployed = client.agent_engines.update(name=args.update, agent=app, config=config)
    else:
        deployed = client.agent_engines.create(agent=app, config=config)
    print(deployed.api_resource.name)


if __name__ == "__main__":
    main()
