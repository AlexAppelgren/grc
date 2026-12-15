#!/usr/bin/env bash
# Rebuild a scratch database from db/migrations and re-scaffold the EF Core entities from it
# (ADR 0071). Run after adding a migration that changes tables; review the diff it makes.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
db="${SCAFFOLD_DB:-cw_scaffold}"
export PGPASSWORD="${POSTGRES_PASSWORD:-postgres-dev-only}"
psql -h localhost -U postgres -q -c "DROP DATABASE IF EXISTS $db WITH (FORCE)" -c "CREATE DATABASE $db OWNER cw_migrator"
psql -h localhost -U postgres -d "$db" -q -c "ALTER SCHEMA public OWNER TO cw_migrator"
for f in "$here"/migrations/*.sql; do
  PGPASSWORD=cw-migrator-dev-only psql -h localhost -U cw_migrator -d "$db" -v ON_ERROR_STOP=1 -q -1 -f "$f" 2>&1 | grep -v NOTICE || true
done
# Scaffold from a throwaway project, so a half-finished change in the API never blocks it.
api="$here/../src/ComplianceWatch.Api"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
cat > "$work/Scaffold.csproj" <<'XML'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="11.0.0" />
    <PackageReference Include="Pgvector.EntityFrameworkCore" Version="0.3.0" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="11.0.1" />
  </ItemGroup>
</Project>
XML
echo 'Console.WriteLine();' > "$work/Program.cs"
echo '<Project />' > "$work/Directory.Build.props"
echo '<Project />' > "$work/Directory.Packages.props"
(cd "$work" && dotnet build -v q -nologo >/dev/null)
rm -rf "$api/Data/Entities" "$api/Data/AppDb.cs"
(cd "$work" && DOTNET_ROLL_FORWARD=Major dotnet ef dbcontext scaffold \
  "Host=localhost;Database=$db;Username=cw_migrator;Password=cw-migrator-dev-only" Npgsql.EntityFrameworkCore.PostgreSQL \
  -o "$api/Data/Entities" --context AppDb --context-dir "$api/Data" --no-onconfiguring \
  --namespace ComplianceWatch.Data.Entities --context-namespace ComplianceWatch.Data --force --no-build 2>&1 | grep -v "^Build" || true)
# The `action` table's class would collide with System.Action; it is CaseAction in C#.
api="$here/../src/ComplianceWatch.Api"
mv "$api/Data/Entities/Action.cs" "$api/Data/Entities/CaseAction.cs"
sed -i 's/\bclass Action\b/class CaseAction/; ' "$api/Data/Entities/CaseAction.cs"
grep -rl --include=*.cs -E '<Action>|Entity<Action>' "$api/Data" | xargs sed -i -E 's/<Action>/<CaseAction>/g'
sed -i -E 's/DbSet<CaseAction> Actions/DbSet<CaseAction> CaseActions/' "$api/Data/AppDb.cs"
