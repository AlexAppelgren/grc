output "app_url" {
  description = "Where people open the app."
  value       = local.app_url
}

output "load_balancer_ip" {
  description = "The internal load balancer's address. SEB's DNS points app_host here."
  value       = google_compute_address.lb.address
}

output "egress_proxy" {
  description = "The explicit egress proxy (HTTPS_PROXY) of the API and the worker. The web server and the agents cannot reach it."
  value       = local.egress_proxy_url
}

output "api_internal_url" {
  description = "The API's run.app address, built into the web image as API_INTERNAL_URL."
  value       = google_cloud_run_v2_service.api.uri
}

output "image_registry" {
  description = "Where the deploy workflow pushes images."
  value       = local.registry
}

output "database_instance" {
  description = "The Cloud SQL instance, for the one-time role setup (README.md step 4)."
  value       = google_sql_database_instance.db.connection_name
}

output "database_private_ip" {
  description = "The database's private address."
  value       = local.db_host
}

output "database_iam_users" {
  description = "The database users of the API and the worker, granted cw_app in db/roles.sql."
  value       = local.db_user
}

output "migrator_secret" {
  description = "The secret that holds cw_migrator's connection string. Its first version is added by hand (README.md step 4)."
  value       = google_secret_manager_secret.migrator_database_url.id
}

output "api_service_account_unique_id" {
  description = "The subject of the Entra ID federated credential (ENTRA.md)."
  value       = google_service_account.run["api"].unique_id
}

output "machine_audience" {
  description = "The audience of the agents' Google ID tokens (MACHINE_AUDIENCE)."
  value       = local.machine_audience
}

output "agent_service_accounts" {
  description = "Each agent's service account: its deploy script runs it as this account, and its machine_principal row names this email as subject."
  value       = { for k, sa in google_service_account.agent : k => sa.email }
}

output "agent_network_attachment" {
  description = "The network attachment the agents' Private Service Connect interfaces use."
  value       = google_compute_network_attachment.agents.id
}

output "agent_staging_bucket" {
  description = "Where the agents' deploy script stages their bundles."
  value       = "gs://${google_storage_bucket.agent_staging.name}"
}

output "github_workload_identity_provider" {
  description = "The workload identity provider for the deploy workflow (GCP_WORKLOAD_IDENTITY_PROVIDER)."
  value       = var.github_repository == "" ? "" : google_iam_workload_identity_pool_provider.github[0].name
}

output "deploy_service_account" {
  description = "The account the deploy workflow impersonates (GCP_DEPLOY_SERVICE_ACCOUNT)."
  value       = google_service_account.deploy.email
}

output "agent_deploy" {
  description = "Everything agents-adk/deploy.py reads: terraform output -json agent_deploy > agent-deploy.json."
  value = {
    project            = var.project_id
    region             = var.agent_region
    model              = var.agent_model
    model_location     = var.gemini_location
    api_base_url       = "${local.app_url}/api/v1"
    machine_audience   = local.machine_audience
    network_attachment = google_compute_network_attachment.agents.id
    dns_domain         = "${var.app_host}."
    vpc_network        = google_compute_network.vpc.name
    staging_bucket     = "gs://${google_storage_bucket.agent_staging.name}"
    service_accounts   = { for k, sa in google_service_account.agent : k => sa.email }
  }
}

output "audit_log_bucket" {
  description = "The log bucket that holds the audit logs."
  value       = google_logging_project_bucket_config.audit.id
}

output "siem_sink_writer" {
  description = "The identity SEB grants the right to write at siem_sink_destination. Empty when no SIEM sink exists."
  value       = var.siem_sink_destination == "" ? "" : google_logging_project_sink.siem[0].writer_identity
}
