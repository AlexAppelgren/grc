# Compliance Watch API, SEB edition. One image, four commands (Program.cs):
#   (no argument) or api   the API             Cloud Run service "api"
#   worker                 outbox and schedules Cloud Run service "worker"
#   migrate                applies db/migrations Cloud Run job "migrate"
#   file-library-baseline  files the library baseline as proposals  Cloud Run job "file-library-baseline"
# Cloud Run passes the command as the container's args, which replace CMD below.
#
# Build context: backend-dotnet/, plus two named contexts: agents=backend/agents (the versioned
# agent definitions the worker reads, AGT-01; only each version's definition and prompt, not
# its notes or evaluation cases) and baseline=backend/apps/library/baseline (the library
# baseline file-library-baseline files, ADR 0065; only its data, not its notes or checker):
#   docker build --build-context agents=backend/agents --build-context baseline=backend/apps/library/baseline backend-dotnet
# Both stages are pinned by digest, so a rebuild of the same
# commit gets the same base (infra/gcp/VERIFICATION.md names the tags and where they came from).

FROM mcr.microsoft.com/dotnet/sdk:11.0.101-resolute@sha256:6a14ece77c00a311b43289dd63ba7ae5aec70242374648fb9c32e629a1434f7d AS build
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
# Restore first, from the project files alone, so a code change reuses the restored layer.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ComplianceWatch.Api/ComplianceWatch.Api.csproj src/ComplianceWatch.Api/
RUN dotnet restore src/ComplianceWatch.Api/ComplianceWatch.Api.csproj
COPY src/ src/
COPY db/migrations/ db/migrations/
# The project copies db/migrations/*.sql into the output, where Migrator looks for them.
# E2ESeed=false leaves the journeys' seed and its test people out of the image.
RUN dotnet publish src/ComplianceWatch.Api/ComplianceWatch.Api.csproj -c Release --no-restore -p:E2ESeed=false -o /app \
    && test -f /app/db/migrations/0001_baseline.sql
# The agent definitions, without what the app never reads: the notes (README.md) and the
# evaluation cases (evals/, eval.yaml). Done here because this stage has a shell and the
# runtime image has none. What is left out is named, so a new file a definition needs is
# never dropped by mistake.
COPY --from=agents . /agents/
RUN find /agents -depth \( -name README.md -o -name eval.yaml -o -name evals \) -exec rm -r {} + \
    && test -f /agents/watch-sweeper/v1/definition.yaml && test -f /agents/watch-sweeper/v1/prompt.md

# Chiseled Ubuntu: no shell, no package manager, a non-root user (app) by default. The -extra
# variant carries ICU and tzdata, which the app needs (InvariantGlobalization is false and
# organisation time zones are named, such as Europe/Stockholm).
FROM mcr.microsoft.com/dotnet/aspnet:11.0.1-resolute-chiseled-extra@sha256:62902a8f21a98ade71a906ba685357939da9c385528ca7b36a3708f04e676e7f
WORKDIR /app
COPY --from=build /app ./
COPY --from=build /agents ./agents/
COPY --from=baseline *.json ./baseline/
COPY --from=baseline summaries/*.json ./baseline/summaries/
COPY --from=baseline provisions/*.json ./baseline/provisions/
COPY --from=baseline corrections/*.json ./baseline/corrections/
# The version /health/ reports. Set by the deploy workflow to the commit it builds.
ARG APP_VERSION=dev
ENV APP_VERSION=$APP_VERSION
# The base image listens on 8080 (ASPNETCORE_HTTP_PORTS), the port Cloud Run sends to.
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "ComplianceWatch.Api.dll"]
CMD ["api"]
