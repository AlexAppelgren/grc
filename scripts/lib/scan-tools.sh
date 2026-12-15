# Scanner pins and the downloader that scripts/prepush.sh and scripts/prepush-seb.sh share.
# Sourced, not run. The caller sets TOOLS (the download folder) and `me` (its name in
# messages) and defines die(). Sourcing also sets `snapshot` and defines gate().
# The pins were read from the pinned actions on 2026-09-19 (docs/plans/Verification_Log.md);
# Terraform 1.17.3 is the version .github/workflows/dotnet.yml installs, its checksums read
# from releases.hashicorp.com on 2026-12-15.
gh=https://github.com
case "$(uname -s)" in
  MINGW*|MSYS*|CYGWIN*) x=.exe
    codeql_url=$gh/github/codeql-action/releases/download/codeql-bundle-v2.27.1/codeql-bundle-win64.tar.gz
    codeql_sha=721209b52b74d0cf742c701eeb452a70f570f236c75dda6087bd4ad2a6f97202
    gitleaks_url=$gh/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_windows_x64.zip
    gitleaks_sha=d29144deff3a68aa93ced33dddf84b7fdc26070add4aa0f4513094c8332afc4e
    osv_url=$gh/google/osv-scanner/releases/download/v2.6.0/osv-scanner_windows_amd64.exe
    osv_sha=e0ed7644118b717b028c249ee9d3515024e55e8510747ca08906eb96765354d6
    trivy_url=$gh/aquasecurity/trivy/releases/download/v0.70.0/trivy_0.70.0_windows-64bit.zip
    trivy_sha=eea5442eab86f9e26cd718d7618d43899e72a83767619e8bee47911bddbfb825
    terraform_url=https://releases.hashicorp.com/terraform/1.17.3/terraform_1.17.3_windows_amd64.zip
    terraform_sha=21755094fca331f6e29c07f8cb43fbf2827416ed35798eea32fcf6dade10b1b9 ;;
  Linux) x=
    codeql_url=$gh/github/codeql-action/releases/download/codeql-bundle-v2.27.1/codeql-bundle-linux64.tar.gz
    codeql_sha=1d380f79896ededc654c7b21fafb3360136f1aeb678ad4df4df9af3910c6b815
    gitleaks_url=$gh/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_linux_x64.tar.gz
    gitleaks_sha=551f6fc83ea457d62a0d98237cbad105af8d557003051f41f3e7ca7b3f2470eb
    osv_url=$gh/google/osv-scanner/releases/download/v2.6.0/osv-scanner_linux_amd64
    osv_sha=ca69b3d3cd08f889a49dc0a383122f71cc528b83803671df5fd874d97485b108
    trivy_url=$gh/aquasecurity/trivy/releases/download/v0.70.0/trivy_0.70.0_Linux-64bit.tar.gz
    trivy_sha=8b4376d5d6befe5c24d503f10ff136d9e0c49f9127a4279fd110b727929a5aa9
    terraform_url=https://releases.hashicorp.com/terraform/1.17.3/terraform_1.17.3_linux_amd64.zip
    terraform_sha=c020da3e2b9e6ab1484119034bfe4233aa2b1669fc10e2455edded020ccd0510 ;;
  *) die "unsupported platform $(uname -s)" ;;
esac

tool() { # tool <dir> <binary> <url> <sha256>: download once, verify, unpack; prints the binary path
  local dir="$TOOLS/$1" file="$TOOLS/$1-${3##*/}"
  if [ ! -x "$dir/$2" ]; then
    mkdir -p "$dir" && printf '*\n' > "$TOOLS/.gitignore"
    [ -f "$file" ] || { echo "prepush: downloading $3" >&2; curl -fsSL -o "$file" "$3"; }
    echo "$4  $file" | sha256sum -c --quiet - >&2 || { rm -f "$file"; die "checksum mismatch for $3"; }
    case "$file" in
      *.tar.gz) tar -xzf "$file" -C "$dir" ;;
      *.zip) python3 -m zipfile -e "$file" "$dir" && chmod +x "$dir/$2" ;; # zipfile drops the executable bit
      *) cp "$file" "$dir/$2" && chmod +x "$dir/$2" ;;
    esac
    rm -f "$file"
  fi
  echo "$dir/$2"
}

# The work as `git add -A` would commit it, as a commit object, without touching the
# index: the secret scan and the change detection both see uncommitted and untracked files.
index="$(git rev-parse --git-path index)"
cp "$index" "$index.prepush"
GIT_INDEX_FILE="$index.prepush" git add -A
snapshot="$(git commit-tree "$(GIT_INDEX_FILE="$index.prepush" git write-tree)" -p HEAD -m "prepush snapshot")"
rm -f "$index.prepush"

timings=()
gate() { # gate <name> <dir> <command...>: run it, time it, stop on failure
  local name="$1" dir="$2" start=$SECONDS; shift 2
  echo; echo "==> $name"
  if ! (cd "$dir" && "$@"); then
    printf '%s\n' "${timings[@]}"
    echo "$me: FAILED gate '$name' after $((SECONDS - start))s" >&2
    echo "$me: reproduce: (cd $dir && $*)" >&2
    exit 1
  fi
  timings+=("$(printf '  %-52s %5ss' "$name" $((SECONDS - start)))")
}
