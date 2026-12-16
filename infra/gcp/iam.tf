# One service account per service, per agent and for the deploy, each with only what it uses.

locals {
  run_accounts = {
    api     = "Compliance Watch API"
    worker  = "Compliance Watch worker (outbox, schedules, scans)"
    web     = "Compliance Watch web server"
    migrate = "Compliance Watch migrate job"
  }

  # The agents that run on Agent Runtime (agents-adk/). The proposer and the confirmer are
  # different accounts, so the API tells them apart and the four-eyes constraint holds.
  agent_accounts = {
    "watch-sweeper"     = "Agent: watch-sweeper (proposes)"
    "library-confirmer" = "Agent: library-confirmer (decides, never proposes)"
    "scope-researcher"  = "Agent: scope-researcher (researches, reads only)"
  }
}

resource "google_service_account" "run" {
  for_each     = local.run_accounts
  account_id   = "cw-${each.key}"
  display_name = each.value
  depends_on   = [google_project_service.this]
}

resource "google_service_account" "agent" {
  for_each     = local.agent_accounts
  account_id   = "cw-agent-${each.key}"
  display_name = each.value
  depends_on   = [google_project_service.this]
}

# The API and the worker call Gemini and the embedding model, and that is the one Vertex AI
# permission they hold. Agent Platform User (roles/aiplatform.user) is not granted: it also
# lets its holder create, change and delete every Vertex AI resource of the project, and
# Google names no narrower predefined role for model calls alone (VERIFICATION.md).
resource "google_project_iam_member" "model_users" {
  for_each = toset(["api", "worker"])
  project  = var.project_id
  role     = google_project_iam_custom_role.model_caller.id
  member   = google_service_account.run[each.key].member
}

# Only the worker starts an agent's run on Agent Runtime (its launcher, a scheduled job).
# The one permission covers :query and :streamQuery. It is granted on the project, so it
# reaches every deployed agent; a grant per agent can only be made once the agent exists,
# which is the deploy's doing (agents-adk/deploy.py) and not Terraform's.
resource "google_project_iam_custom_role" "agent_starter" {
  role_id     = "cwAgentStarter"
  title       = "Compliance Watch: start an agent's run"
  description = "Send a query to an agent deployed on Agent Runtime. No access to models, data or other resources."
  permissions = ["aiplatform.reasoningEngines.query"]
}

resource "google_project_iam_member" "agent_starter" {
  for_each = toset(["worker"])
  project  = var.project_id
  role     = google_project_iam_custom_role.agent_starter.id
  member   = google_service_account.run[each.key].member
}

# Their database logins (IAM database authentication).
resource "google_project_iam_member" "sql" {
  for_each = {
    for pair in setproduct(["api", "worker"], ["roles/cloudsql.client", "roles/cloudsql.instanceUser"]) :
    "${pair[0]}-${pair[1]}" => { sa = pair[0], role = pair[1] }
  }
  project = var.project_id
  role    = each.value.role
  member  = google_service_account.run[each.value.sa].member
}

resource "google_secret_manager_secret_iam_member" "migrator_url" {
  secret_id = google_secret_manager_secret.migrator_database_url.id
  role      = "roles/secretmanager.secretAccessor"
  member    = google_service_account.run["migrate"].member
}

# Agents call Gemini and nothing else on the platform: no agent holds
# aiplatform.reasoningEngines.query, with which one agent could start another, the proposer
# the confirmer. The API and the worker hold the same role for their own model calls.
resource "google_project_iam_custom_role" "model_caller" {
  role_id     = "cwModelCaller"
  title       = "Compliance Watch: call models"
  description = "Generate content and embeddings with Gemini on Vertex AI. No access to agents, data or other resources."
  permissions = ["aiplatform.endpoints.predict"]
}

resource "google_project_iam_member" "agent_models" {
  for_each = local.agent_accounts
  project  = var.project_id
  role     = google_project_iam_custom_role.model_caller.id
  member   = google_service_account.agent[each.key].member
}

# An agent signs its own Google ID token for the API (MACHINE_AUDIENCE). Where the runtime's
# metadata server does not issue one, the agent asks the IAM Credentials API to, for its own
# account only: the grant is on each account itself, never project-wide.
resource "google_service_account_iam_member" "agent_self_id_token" {
  for_each           = local.agent_accounts
  service_account_id = google_service_account.agent[each.key].name
  role               = "roles/iam.serviceAccountOpenIdTokenCreator"
  member             = google_service_account.agent[each.key].member
}

# Sessions are kept in the agent's memory for one query (agents-adk, in_memory_sessions), so
# no agent holds a managed-sessions role.

# The Vertex AI service agent joins Agent Runtime to the VPC through the network attachment
# (Compute Network Admin, or this narrower custom role the PSC interface guide names) and
# peers the private zone of app_host into the agents' network (DNS Peer).
resource "google_project_service_identity" "aiplatform" {
  provider = google-beta
  service  = "aiplatform.googleapis.com"
}

resource "google_project_iam_custom_role" "agent_network_attach" {
  role_id     = "cwAgentNetworkAttach"
  title       = "Compliance Watch: attach Agent Runtime to the VPC"
  description = "Lets the Vertex AI service agent accept Agent Runtime on the network attachment."
  permissions = ["compute.networkAttachments.get", "compute.networkAttachments.update", "compute.regionOperations.get"]
}

resource "google_project_iam_member" "aiplatform_agent_network" {
  for_each = {
    attach   = google_project_iam_custom_role.agent_network_attach.id
    dns_peer = "roles/dns.peer"
  }
  project = var.project_id
  role    = each.value
  member  = google_project_service_identity.aiplatform.member
}

# ---------------------------------------------------------------- deploy from GitHub

resource "google_service_account" "deploy" {
  account_id   = "cw-deploy"
  display_name = "Compliance Watch deploy (GitHub Actions)"
  depends_on   = [google_project_service.this]
}

resource "google_artifact_registry_repository_iam_member" "deploy_push" {
  location   = google_artifact_registry_repository.app.location
  repository = google_artifact_registry_repository.app.name
  role       = "roles/artifactregistry.writer"
  member     = google_service_account.deploy.member
}

# Deploys a new revision of api, worker and web and updates and runs the migrate job.
resource "google_project_iam_member" "deploy_run" {
  project = var.project_id
  role    = "roles/run.developer"
  member  = google_service_account.deploy.member
}

# A deploy keeps each service's own account; deploying with it needs actAs on it.
resource "google_service_account_iam_member" "deploy_act_as" {
  for_each           = local.run_accounts
  service_account_id = google_service_account.run[each.key].name
  role               = "roles/iam.serviceAccountUser"
  member             = google_service_account.deploy.member
}

resource "google_iam_workload_identity_pool" "github" {
  count                     = var.github_repository == "" ? 0 : 1
  workload_identity_pool_id = "github"
  display_name              = "GitHub Actions"
  depends_on                = [google_project_service.this]
}

# Only the deploy workflow of the named repository, as it stands on the deploy branch, run from
# that branch in the named GitHub environment, can exchange its GitHub token for the deploy
# account's. A copy of the workflow on another branch names another ref and is refused, so a
# person who can push a branch cannot become the deployer. No service account key exists.
#
# The claim is workflow_ref, "the ref path to the workflow". job_workflow_ref is documented
# for jobs that use a reusable workflow, and the deploy job is not one (VERIFICATION.md).
resource "google_iam_workload_identity_pool_provider" "github" {
  count                              = var.github_repository == "" ? 0 : 1
  workload_identity_pool_id          = google_iam_workload_identity_pool.github[0].workload_identity_pool_id
  workload_identity_pool_provider_id = "github"
  display_name                       = "GitHub Actions OIDC"
  attribute_mapping = {
    "google.subject"          = "assertion.sub"
    "attribute.repository"    = "assertion.repository"
    "attribute.repository_id" = "assertion.repository_id"
    "attribute.environment"   = "assertion.environment"
    "attribute.workflow_ref"  = "assertion.workflow_ref"
  }
  attribute_condition = join(" && ", [
    "assertion.repository == '${var.github_repository}'",
    "assertion.repository_id == '${var.github_repository_id}'",
    "assertion.environment == '${var.github_deploy_environment}'",
    "assertion.ref == 'refs/heads/${var.github_deploy_branch}'",
    "assertion.workflow_ref == '${var.github_repository}/.github/workflows/deploy-gcp.yml@refs/heads/${var.github_deploy_branch}'",
  ])
  oidc {
    issuer_uri = "https://token.actions.githubusercontent.com"
  }
}

resource "google_service_account_iam_member" "deploy_wif" {
  count              = var.github_repository == "" ? 0 : 1
  service_account_id = google_service_account.deploy.name
  role               = "roles/iam.workloadIdentityUser"
  member             = "principalSet://iam.googleapis.com/${google_iam_workload_identity_pool.github[0].name}/attribute.repository_id/${var.github_repository_id}"
}
