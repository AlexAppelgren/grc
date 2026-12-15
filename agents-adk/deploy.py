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
"""

import argparse
import importlib
import json
import sys
from pathlib import Path

from cw_agents.settings import LIMITS, Settings

HERE = Path(__file__).resolve().parent
DEFINITIONS = HERE.parent / "backend" / "agents"
PACKAGES = {"watch-sweeper": "watch_sweeper", "library-confirmer": "library_confirmer", "scope-researcher": "scope_researcher"}


def newest_version(key: str) -> Path:
    return max((DEFINITIONS / key).glob("v*"), key=lambda p: int(p.name[1:]))


def requirements() -> list[str]:
    lines = (HERE / "requirements.txt").read_text(encoding="utf-8").splitlines()
    return [line.strip() for line in lines if line.strip() and not line.startswith("#")]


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
        "labels": {"app": "compliance-watch", "agent": args.agent, "definition": folder.name},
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
