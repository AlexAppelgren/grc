#!/usr/bin/env python3
"""Which registered sources can the agents read? (ADR 0077)

    python3 scripts/check-sources-seb.py [--json] [URL ...]

Runs the source gateway's own fetcher (`ComplianceWatch.Api fetch-source --summary`) over every
address of the library baseline's registered sources (backend/apps/library/baseline/sources.json),
or over the addresses given, and prints one line per address: how the fetch ended, the reason, the
HTTP status, how many characters and links an agent would get, and any risk flag. No agent, no
model and no database take part, and nothing is stored.

The allowlist is FETCH_ALLOWED_HOSTS when set, else the default of `regulator_hosts` in
infra/gcp/variables.tf, which is what a deployment gets. The proxy is EGRESS_PROXY_URL, else
HTTPS_PROXY; with neither nothing is fetched. A site can answer one network and refuse another, so
run it from the network the worker leaves through before you trust the list.

Exit code: 0 when every address gave an agent a page with text, 1 otherwise, 2 for a usage error.
"""
import json
import os
import re
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
PROJECT = ROOT / "backend-dotnet" / "src" / "ComplianceWatch.Api"
SOURCES = ROOT / "backend" / "apps" / "library" / "baseline" / "sources.json"
VARIABLES = ROOT / "infra" / "gcp" / "variables.tf"
WORKERS = 6


def deployed_allowlist() -> str:
    block = re.search(r'variable "regulator_hosts" \{.*?default = \[(.*?)\]', VARIABLES.read_text(encoding="utf-8"), re.DOTALL)
    if not block:
        sys.exit("check-sources: no default for regulator_hosts in infra/gcp/variables.tf")
    return ",".join(re.findall(r'"([^"]+)"', block.group(1)))


def registered() -> list[str]:
    return [source["url"] for source in json.loads(SOURCES.read_text(encoding="utf-8"))["sources"]]


def fetch(url: str, env: dict[str, str]) -> dict:
    done = subprocess.run(["dotnet", str(PROJECT / "bin/Debug/net11.0/ComplianceWatch.Api.dll"), "fetch-source", "--summary", url],
                          env=env, capture_output=True, text=True, timeout=300, check=False)
    try:
        return json.loads(done.stdout)
    except json.JSONDecodeError:
        return {"url": url, "status": "failed", "reasonCode": "command_error", "httpStatus": None, "characters": 0, "linkCount": 0, "riskFlags": []}


def main() -> int:
    args = sys.argv[1:]
    as_json = "--json" in args
    urls = [a for a in args if a != "--json"]
    if any(a.startswith("-") for a in urls):
        print(__doc__.split("\n\n")[1], file=sys.stderr)
        return 2
    env = dict(os.environ)
    dotnet_root = env.setdefault("DOTNET_ROOT", str(Path.home() / ".dotnet"))
    env["PATH"] = dotnet_root + os.pathsep + env.get("PATH", "")
    env.update(DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
    env.setdefault("CW_ENVIRONMENT", "local")
    # The command opens no database connection; the settings still need the two addresses to load.
    env.setdefault("DATABASE_URL", "postgres://cw_app:cw-app-dev-only@localhost:5432/compliance_watch")
    env.setdefault("MIGRATOR_DATABASE_URL", "postgres://cw_migrator:cw-migrator-dev-only@localhost:5432/compliance_watch")
    env.setdefault("EGRESS_PROXY_URL", env.get("HTTPS_PROXY") or env.get("https_proxy") or "")
    env.setdefault("FETCH_ALLOWED_HOSTS", deployed_allowlist())

    if subprocess.run(["dotnet", "build", str(PROJECT), "-v", "q", "--nologo"], env=env, capture_output=True, check=False).returncode != 0:
        print("check-sources: the build failed; run 'dotnet build' in backend-dotnet to see why", file=sys.stderr)
        return 2
    urls = urls or registered()
    with ThreadPoolExecutor(WORKERS) as pool:
        results = list(pool.map(lambda url: fetch(url, env), urls))

    readable = [r for r in results if r["status"] == "done" and r["httpStatus"] == 200 and r["characters"] > 0]
    if as_json:
        print(json.dumps(results, indent=2))
    else:
        for r in results:
            print(f'{r["status"]:8} {r.get("reasonCode") or "-":28} {r["httpStatus"] or "-":>4} {r["characters"]:>6} chars {r["linkCount"]:>4} links '
                  f'{",".join(r["riskFlags"]) or "-":22} {r["url"]}')
        print(f"\n{len(readable)} of {len(results)} addresses gave an agent a page with text.")
    return 0 if len(readable) == len(results) else 1


if __name__ == "__main__":
    sys.exit(main())
