# Plans the whole module against mocked providers: every expression evaluates, every
# for_each has known keys and the choices below hold, without credentials or a project.
# Run: terraform init -backend=false && terraform test

mock_provider "google" {}
mock_provider "google-beta" {}

variables {
  project_id                      = "seb-cw-test"
  environment                     = "test"
  app_host                        = "compliance.example.internal"
  certificate_manager_certificate = "projects/seb-cw-test/locations/europe-north1/certificates/compliance"
  entra_tenant_id                 = "00000000-0000-0000-0000-000000000001"
  entra_client_id                 = "00000000-0000-0000-0000-000000000002"
  github_repository               = "example/compliance-watch"
  github_repository_id            = "123456789"
}

run "plan" {
  command = plan

  assert {
    condition     = google_cloud_run_v2_service.api.ingress == "INGRESS_TRAFFIC_INTERNAL_ONLY" && google_cloud_run_v2_service.web.ingress == "INGRESS_TRAFFIC_INTERNAL_ONLY" && google_cloud_run_v2_service.worker.ingress == "INGRESS_TRAFFIC_INTERNAL_ONLY"
    error_message = "Every service takes internal traffic only."
  }

  assert {
    condition     = google_cloud_run_v2_service.worker.template[0].scaling[0].min_instance_count == 1
    error_message = "The worker keeps one instance up for its loops."
  }

  assert {
    condition     = google_sql_database_instance.db.settings[0].ip_configuration[0].ipv4_enabled == false
    error_message = "The database has no public address."
  }

  assert {
    condition     = contains([for f in google_sql_database_instance.db.settings[0].database_flags : "${f.name}=${f.value}"], "cloudsql.iam_authentication=on")
    error_message = "IAM database authentication is on."
  }

  assert {
    condition     = google_sql_database_instance.db.settings[0].backup_configuration[0].point_in_time_recovery_enabled
    error_message = "Point-in-time recovery is on."
  }

  assert {
    condition     = google_storage_bucket.evidence.uniform_bucket_level_access && google_storage_bucket.evidence.versioning[0].enabled
    error_message = "The evidence bucket has uniform access and versioning."
  }

  assert {
    condition     = google_compute_forwarding_rule.app.load_balancing_scheme == "INTERNAL_MANAGED"
    error_message = "The load balancer is internal."
  }

  assert {
    condition = alltrue([
      for k in ["CW_ENVIRONMENT", "DATABASE_URL", "MIGRATOR_DATABASE_URL", "DB_IAM_AUTH", "DB_SERVER_CA", "APP_BASE_URL", "ENTRA_TENANT_ID",
        "ENTRA_CLIENT_ID", "ENTRA_FEDERATED_CREDENTIAL", "STEP_UP_AUTH_CONTEXT", "STEP_UP_FRESHNESS_MINUTES",
        "SESSION_IDLE_MINUTES", "SESSION_ABSOLUTE_HOURS", "MACHINE_AUDIENCE", "ENTRA_API_AUDIENCE", "API_BUDGET_MS",
        "PAGE_SIZE_DEFAULT", "PAGE_SIZE_MAX", "FEEDBACK_PER_HOUR", "MOCK_ADAPTERS", "E2E_MODE", "GCP_PROJECT",
        "GEMINI_LOCATION", "GEMINI_MODEL", "EMBEDDING_MODEL", "EMBEDDING_DIMENSIONS", "STORAGE_BUCKET", "SCANNER_HOST",
      "SCANNER_PORT", "SMTP_HOST", "SMTP_PORT", "MAIL_FROM", "DATA_PROTECTION_KMS_KEY"] :
      contains(keys(local.env.api), k) && contains(keys(local.env.worker), k)
    ])
    error_message = "The API and the worker get every setting Platform/Settings.cs reads (APP_VERSION comes from the image, LOCAL_STORAGE_PATH is never set)."
  }

  assert {
    condition     = !contains(keys(local.env.api), "LOCAL_STORAGE_PATH") && local.env.api.MOCK_ADAPTERS == "false" && local.env.api.E2E_MODE == "false"
    error_message = "No production shortcut is set."
  }

  assert {
    condition     = length(google_secret_manager_secret.entra_client_secret) == 0 && local.env.api.ENTRA_FEDERATED_CREDENTIAL == "true"
    error_message = "By default the API signs in to Entra ID through the federated credential and no client secret exists."
  }

  assert {
    condition = (strcontains(google_iam_workload_identity_pool_provider.github[0].attribute_condition, "assertion.ref == 'refs/heads/main'")
    && strcontains(google_iam_workload_identity_pool_provider.github[0].attribute_condition, "assertion.job_workflow_ref == 'example/compliance-watch/.github/workflows/deploy-gcp.yml@refs/heads/main'"))
    error_message = "Only the deploy workflow as it stands on the deploy branch, run from that branch, can become the deployer."
  }

  assert {
    condition     = toset(keys(google_project_iam_member.model_users)) == toset(["api", "worker"])
    error_message = "Only the API and the worker hold Agent Platform User; no agent can start another (the proposer the confirmer)."
  }

  assert {
    condition     = google_service_account.agent["watch-sweeper"].account_id != google_service_account.agent["library-confirmer"].account_id
    error_message = "The proposer and the confirmer run as different service accounts."
  }

  assert {
    condition = (google_cloud_run_v2_job.file_library_baseline.template[0].template[0].containers[0].args == tolist(["file-library-baseline"])
      && contains(keys(local.env.baseline), "DATABASE_URL") && local.env.baseline.DB_IAM_AUTH == "true"
    && google_cloud_run_v2_job.file_library_baseline.template[0].template[0].max_retries == 0)
    error_message = "The baseline job runs the baseline command on a database user signed in through IAM, and is never retried blind."
  }
}
