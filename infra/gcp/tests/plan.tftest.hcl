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

# Addresses and names the cloud would assign, given at plan time so the rules built from
# them can be read.
override_resource {
  target          = google_compute_address.lb
  override_during = plan
  values          = { address = "10.20.2.2" }
}

override_resource {
  target          = google_compute_address.egress_proxy
  override_during = plan
  values          = { address = "10.20.2.3" }
}

override_resource {
  target          = google_network_security_url_lists.regulators
  override_during = plan
  values          = { id = "projects/seb-cw-test/locations/europe-north1/urlLists/cw-regulators" }
}

override_resource {
  target          = google_network_security_url_lists.registers
  override_during = plan
  values          = { id = "projects/seb-cw-test/locations/europe-north1/urlLists/cw-registers" }
}

override_resource {
  target          = google_network_security_url_lists.platform
  override_during = plan
  values          = { id = "projects/seb-cw-test/locations/europe-north1/urlLists/cw-platform" }
}

override_resource {
  target          = google_compute_subnetwork.run
  override_during = plan
  values          = { id = "projects/seb-cw-test/regions/europe-north1/subnetworks/cw-run" }
}

override_resource {
  target          = google_compute_subnetwork.worker
  override_during = plan
  values          = { id = "projects/seb-cw-test/regions/europe-north1/subnetworks/cw-worker" }
}

override_resource {
  target          = google_kms_crypto_key.registry
  override_during = plan
  values          = { id = "projects/seb-cw-test/locations/europe-north1/keyRings/cw-test/cryptoKeys/registry" }
}

override_resource {
  target          = google_kms_crypto_key.secrets
  override_during = plan
  values          = { id = "projects/seb-cw-test/locations/europe-north1/keyRings/cw-test/cryptoKeys/secrets" }
}

override_resource {
  target          = google_kms_crypto_key.logs
  override_during = plan
  values          = { id = "projects/seb-cw-test/locations/europe-north1/keyRings/cw-test/cryptoKeys/logs" }
}

override_resource {
  target          = google_project_iam_custom_role.model_caller
  override_during = plan
  values          = { id = "projects/seb-cw-test/roles/cwModelCaller" }
}

override_resource {
  target          = google_project_iam_custom_role.agent_starter
  override_during = plan
  values          = { id = "projects/seb-cw-test/roles/cwAgentStarter" }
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
    condition = ({ for k, m in google_storage_bucket_iam_member.evidence : k => m.role } == {
      api-create = "roles/storage.objectCreator"
      api-read   = "roles/storage.objectViewer"
      worker     = "roles/storage.objectUser"
    })
    error_message = "The API may store and read evidence and never delete or overwrite it; only the worker may delete a file."
  }

  assert {
    condition     = one(one(google_storage_bucket.evidence.lifecycle_rule).condition).days_since_noncurrent_time == 30 && one(one(google_storage_bucket.evidence.lifecycle_rule).action).type == "Delete"
    error_message = "A deleted or replaced evidence file can be brought back for 30 days, and the only lifecycle rule removes old versions, never live files."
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
    condition = (toset(keys(google_project_iam_member.model_users)) == toset(["api", "worker"])
      && toset(google_project_iam_custom_role.model_caller.permissions) == toset(["aiplatform.endpoints.predict"])
      && toset(google_project_iam_custom_role.agent_starter.permissions) == toset(["aiplatform.reasoningEngines.query"])
      && toset(keys(google_project_iam_member.agent_starter)) == toset(["worker"])
      && alltrue([for r in values(google_project_iam_member.model_users) : r.role == "projects/seb-cw-test/roles/cwModelCaller"])
    && alltrue([for r in values(google_project_iam_member.agent_starter) : r.role == "projects/seb-cw-test/roles/cwAgentStarter"]))
    error_message = "The API and the worker may call models and hold no predefined Vertex AI role. Only the worker may start an agent's run, and no agent can start another (the proposer the confirmer)."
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

  assert {
    condition = (google_cloud_run_v2_job.reindex_library.template[0].template[0].containers[0].args == tolist(["reindex-library"])
    && google_cloud_run_v2_job.reindex_library.template[0].template[0].max_retries == 0)
    error_message = "The reindex job runs the reindex command, and is never retried blind."
  }

  # The source gateway (ADR 0077): the agents reach the app and nothing else, and the
  # worker is the only workload the proxy lets through to a regulator's site.
  assert {
    condition = (google_compute_firewall.agents_allow.name == "cw-agents-allow-app"
      && google_compute_firewall.agents_allow.destination_ranges == toset(["10.20.2.2/32"])
      && length(google_compute_firewall.agents_allow.allow) == 1
    && one(google_compute_firewall.agents_allow.allow).ports == tolist(["443"]))
    error_message = "The agents' subnet may reach the load balancer on 443 and nothing else: not the egress proxy."
  }

  assert {
    condition     = google_compute_firewall.agents_deny.priority > google_compute_firewall.agents_allow.priority && google_compute_firewall.agents_deny.destination_ranges == toset(["0.0.0.0/0"])
    error_message = "Everything else from the agents' subnet is denied."
  }

  assert {
    condition = alltrue([
      for r in [google_network_security_gateway_security_policy_rule.worker_to_regulators,
        google_network_security_gateway_security_policy_rule.worker_to_registers,
        google_network_security_gateway_security_policy_rule.services_to_platform,
      google_network_security_gateway_security_policy_rule.worker_to_platform] :
      !strcontains(r.session_matcher, var.agent_attachment_cidr)
    ])
    error_message = "No rule of the egress proxy names the agents' subnet as a source."
  }

  assert {
    condition     = google_network_security_gateway_security_policy_rule.worker_to_regulators.session_matcher == "inIpRange(source.ip, '10.20.1.0/26') && inUrlList(host(), 'projects/seb-cw-test/locations/europe-north1/urlLists/cw-regulators')"
    error_message = "Only the worker's subnet may ask the proxy for a regulator's site."
  }

  assert {
    condition     = !strcontains(google_network_security_gateway_security_policy_rule.services_to_platform.session_matcher, "cw-regulators") && !strcontains(google_network_security_gateway_security_policy_rule.worker_to_platform.session_matcher, "cw-regulators")
    error_message = "The platform rules reach no regulator's site, so the API cannot fetch one."
  }

  assert {
    condition = (google_cloud_run_v2_service.worker.template[0].vpc_access[0].network_interfaces[0].subnetwork == google_compute_subnetwork.worker.id
      && google_cloud_run_v2_service.api.template[0].vpc_access[0].network_interfaces[0].subnetwork == google_compute_subnetwork.run.id
    && google_compute_subnetwork.worker.ip_cidr_range != google_compute_subnetwork.run.ip_cidr_range)
    error_message = "The worker has a subnet of its own, so the proxy can tell it from the API."
  }

  assert {
    condition = (local.env.worker.FETCH_ALLOWED_HOSTS == join(",", var.regulator_hosts)
      && local.env.api.FETCH_ALLOWED_HOSTS == local.env.worker.FETCH_ALLOWED_HOSTS
      && toset(split(",", local.env.worker.FETCH_ALLOWED_HOSTS)) == toset(google_network_security_url_lists.regulators.values)
    && local.env.worker.EGRESS_PROXY_URL == "http://10.20.2.3:8888")
    error_message = "The worker's fetch allowlist is the list the proxy's regulator rule allows, and its fetcher is bound to the proxy."
  }

  assert {
    condition     = length(setintersection(keys(output.agent_deploy), ["egress_proxy_url", "allowed_hosts"])) == 0
    error_message = "The agents' deploy is given no proxy and no host list: they reach nothing outside the app."
  }

  # What the database logs (review finding 13).
  assert {
    condition = alltrue([
      for flag in ["log_connections=on", "log_disconnections=on", "log_checkpoints=on", "log_lock_waits=on", "log_temp_files=0",
      "cloudsql.enable_pgaudit=on", "pgaudit.log=role,ddl"] :
      contains([for f in google_sql_database_instance.db.settings[0].database_flags : "${f.name}=${f.value}"], flag)
    ])
    error_message = "The database logs connections, disconnections, checkpoints, lock waits and temporary files, and pgAudit records changes to roles and the schema."
  }

  # Flow logs and Private Google Access (review finding 22). The proxy-only subnet takes no
  # flow logs; the agents' subnet has no Private Google Access on purpose (.trivyignore.yaml).
  assert {
    condition = alltrue([
      for s in [google_compute_subnetwork.run, google_compute_subnetwork.worker, google_compute_subnetwork.frontend, google_compute_subnetwork.agents] :
      length(s.log_config) == 1
    ])
    error_message = "Every subnet that can carry flow logs has them on."
  }

  assert {
    condition = (alltrue([
      for s in [google_compute_subnetwork.run, google_compute_subnetwork.worker, google_compute_subnetwork.frontend] :
      s.private_ip_google_access == true
    ]) && google_compute_subnetwork.agents.private_ip_google_access == false)
    error_message = "Private Google Access is on for the subnets of the services and the load balancer, and off for the agents' subnet, which reaches the app and nothing else."
  }

  # The agents' staging bucket (review finding 14).
  assert {
    condition = (google_storage_bucket.agent_staging.versioning[0].enabled
      && google_storage_bucket.agent_staging.public_access_prevention == "enforced"
      && length(google_storage_bucket.agent_staging.encryption) == 1
    && google_kms_key_ring.agents.location == lower(google_storage_bucket.agent_staging.location))
    error_message = "The agents' staging bucket is versioned, closed to the public and encrypted with a key in its own region."
  }

  # The agents' network attachment (review finding 3).
  assert {
    condition     = google_compute_network_attachment.agents.connection_preference == "ACCEPT_MANUAL" && google_compute_network_attachment.agents.producer_accept_lists == null
    error_message = "The agents' network attachment accepts only projects on its accept list, and Terraform puts none there: Agent Runtime adds its own tenant project."
  }

  # Customer-managed keys on the images and the secrets (review finding 14).
  assert {
    condition = (google_artifact_registry_repository.app.kms_key_name == "projects/seb-cw-test/locations/europe-north1/keyRings/cw-test/cryptoKeys/registry"
      && google_artifact_registry_repository.dockerhub.kms_key_name == google_artifact_registry_repository.app.kms_key_name
    && google_secret_manager_secret.migrator_database_url.replication[0].user_managed[0].replicas[0].customer_managed_encryption[0].kms_key_name == "projects/seb-cw-test/locations/europe-north1/keyRings/cw-test/cryptoKeys/secrets")
    error_message = "Both image repositories and the migrator's secret are encrypted with SEB's own keys."
  }

  # Audit logging (review finding 4).
  assert {
    condition = alltrue([
      for service in ["cloudsql.googleapis.com", "storage.googleapis.com", "secretmanager.googleapis.com", "cloudkms.googleapis.com", "aiplatform.googleapis.com"] :
      toset([for c in google_project_iam_audit_config.data_access[service].audit_log_config : c.log_type]) == toset(["ADMIN_READ", "DATA_READ", "DATA_WRITE"])
      && alltrue([for c in google_project_iam_audit_config.data_access[service].audit_log_config : c.exempted_members == null])
    ])
    error_message = "Data Access audit logs are on, with nobody exempted, for every service that holds SEB's data."
  }

  assert {
    condition = (google_logging_project_bucket_config.audit.location == "europe-north1"
      && google_logging_project_bucket_config.audit.retention_days == 400
    && google_logging_project_bucket_config.audit.cmek_settings[0].kms_key_name == "projects/seb-cw-test/locations/europe-north1/keyRings/cw-test/cryptoKeys/logs")
    error_message = "The audit bucket is in the app's region, keeps an entry 400 days by default and is encrypted with SEB's own key."
  }

  assert {
    condition = (google_logging_project_sink.audit.destination == "logging.googleapis.com/projects/seb-cw-test/locations/europe-north1/buckets/cw-audit"
      && alltrue([for name in ["activity", "data_access", "system_event", "policy"] : strcontains(google_logging_project_sink.audit.filter, "log_id(\"cloudaudit.googleapis.com/${name}\")")])
      && length(google_logging_project_sink.audit.exclusions) == 0
    && length(google_logging_project_sink.siem) == 0)
    error_message = "Every audit log goes to the audit bucket with nothing excluded, and no SIEM sink exists until SEB names a destination."
  }

  # Alerts (review finding 5).
  assert {
    condition = (toset(keys(google_monitoring_alert_policy.error_log)) == toset(["api", "worker"])
      && alltrue([for k, p in google_monitoring_alert_policy.error_log :
        p.enabled != false && p.conditions[0].condition_matched_log[0].filter == "resource.type=\"cloud_run_revision\" AND resource.labels.service_name=\"${k}\" AND severity>=ERROR"
    && p.alert_strategy[0].notification_rate_limit[0].period == "300s"]))
    error_message = "An entry of severity ERROR or above in the API's or the worker's log opens an alert, at most one notification every five minutes."
  }

  assert {
    condition = (toset(keys(google_monitoring_alert_policy.sql)) == toset(["cpu", "disk", "connections"])
      && google_monitoring_alert_policy.sql["cpu"].conditions[0].condition_threshold[0].threshold_value == 0.8
      && google_monitoring_alert_policy.sql["disk"].conditions[0].condition_threshold[0].threshold_value == 0.8
      && google_monitoring_alert_policy.sql["connections"].conditions[0].condition_threshold[0].threshold_value == 320
      && alltrue([for p in google_monitoring_alert_policy.sql :
        p.enabled != false && p.conditions[0].condition_threshold[0].comparison == "COMPARISON_GT" && p.conditions[0].condition_threshold[0].duration == "300s"
    && strcontains(p.conditions[0].condition_threshold[0].filter, "resource.type=\"cloudsql_database\"")]))
    error_message = "The database's CPU, disk and connections each open an alert above their threshold for five minutes."
  }

  assert {
    condition = (google_monitoring_uptime_check_config.app.checker_type == "VPC_CHECKERS"
      && google_monitoring_uptime_check_config.app.period == "60s"
      && google_monitoring_uptime_check_config.app.http_check[0].use_ssl == true
      && google_monitoring_uptime_check_config.app.http_check[0].path == "/robots.txt"
      && google_service_directory_endpoint.app.address == "10.20.2.2"
      && google_service_directory_endpoint.app.port == 443
    && google_monitoring_alert_policy.uptime.enabled != false)
    error_message = "A private uptime check asks the load balancer over TLS every minute, and a failing check opens an alert."
  }

  assert {
    condition = (google_compute_firewall.uptime_checkers.direction == "INGRESS"
      && google_compute_firewall.uptime_checkers.source_ranges == toset(["35.199.192.0/19"])
      && google_compute_firewall.uptime_checkers.destination_ranges == toset(["10.20.2.2/32"])
      && length(google_compute_firewall.uptime_checkers.allow) == 1
    && one(google_compute_firewall.uptime_checkers.allow).ports == tolist(["443"]))
    error_message = "Google's uptime checkers may reach the load balancer on 443 and nothing else."
  }

  # The worker's register lookups (review finding 7).
  assert {
    condition = (google_network_security_gateway_security_policy_rule.worker_to_registers.session_matcher == "inIpRange(source.ip, '10.20.1.0/26') && inUrlList(host(), 'projects/seb-cw-test/locations/europe-north1/urlLists/cw-registers')"
      && google_network_security_gateway_security_policy_rule.worker_to_registers.basic_profile == "ALLOW"
    && toset(google_network_security_url_lists.registers.values) == toset(["api.gleif.org", "www.fi.se", "euclid.eba.europa.eu"]))
    error_message = "Only the worker's subnet may ask the proxy for a register, and the registers are GLEIF, Finansinspektionen and the EBA."
  }

  assert {
    condition = (!strcontains(google_network_security_gateway_security_policy_rule.services_to_platform.session_matcher, "cw-registers")
      && !contains(split(",", local.env.worker.FETCH_ALLOWED_HOSTS), "api.gleif.org")
    && !contains(split(",", local.env.worker.FETCH_ALLOWED_HOSTS), "euclid.eba.europa.eu"))
    error_message = "The API's subnet reaches no register, and the registers that are not regulator sites are not on the source gateway's list, so no agent can ask for them."
  }

  assert {
    condition = (google_compute_firewall.run_deny_private.direction == "EGRESS"
      && google_compute_firewall.run_deny_private.source_ranges == toset([var.run_subnet_cidr, var.worker_subnet_cidr])
      && google_compute_firewall.run_deny_private.destination_ranges == toset(["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16"])
      && one(google_compute_firewall.run_deny_private.deny).protocol == "all"
    && one(google_compute_firewall.run_deny_private.deny).ports == null)
    error_message = "The Cloud Run subnets are denied every private address, on every protocol and port."
  }

  assert {
    condition = (google_compute_firewall.run_allow_proxy.destination_ranges == toset(["10.20.2.3/32"])
      && length(google_compute_firewall.run_allow_proxy.allow) == 1
      && one(google_compute_firewall.run_allow_proxy.allow).protocol == "tcp"
      && one(google_compute_firewall.run_allow_proxy.allow).ports == tolist(["8888"])
    && google_compute_firewall.run_allow_proxy.priority < google_compute_firewall.run_deny_private.priority)
    error_message = "The Cloud Run subnets reach the egress proxy's one address on its one port."
  }

  assert {
    condition = (google_compute_firewall.run_allow_database.destination_ranges == toset([var.private_services_cidr])
      && length(google_compute_firewall.run_allow_database.allow) == 1
      && one(google_compute_firewall.run_allow_database.allow).protocol == "tcp"
      && one(google_compute_firewall.run_allow_database.allow).ports == tolist(["5432"])
    && google_compute_firewall.run_allow_database.priority < google_compute_firewall.run_deny_private.priority)
    error_message = "The Cloud Run subnets reach the database's range on PostgreSQL's port only."
  }

  assert {
    condition     = length(google_compute_firewall.worker_allow_smtp) == 0
    error_message = "With no mail relay named, no rule opens SEB's network to the worker."
  }

  assert {
    condition = alltrue([for r in [google_compute_firewall.run_allow_proxy, google_compute_firewall.run_allow_database] :
    r.direction == "EGRESS" && r.source_ranges == toset([var.run_subnet_cidr, var.worker_subnet_cidr])])
    error_message = "The allow rules are egress rules for the Cloud Run subnets, and name no other source."
  }

  assert {
    condition = one([for e in google_cloud_run_v2_job.migrate.template[0].template[0].containers[0].env :
    e.value_source[0].secret_key_ref[0].version if e.name == "MIGRATOR_DATABASE_URL"]) == "1"
    error_message = "The migrate job reads a numbered version of the migrator's secret, never latest."
  }

  assert {
    condition = alltrue([for c in [google_cloud_run_v2_service.api.template[0].containers[0], google_cloud_run_v2_service.worker.template[0].containers[0]] :
    c.liveness_probe[0].http_get[0].path == "/live/" && c.startup_probe[0].http_get[0].path == "/health/"])
    error_message = "The API and the worker start once the database answers (/health/) and are restarted only when the process itself stops answering (/live/), never because the database is slow."
  }

  assert {
    condition = (google_cloud_run_v2_service.web.template[0].containers[0].startup_probe[0].http_get[0].path == "/robots.txt"
    && google_cloud_run_v2_service.web.template[0].containers[0].liveness_probe[0].http_get[0].path == "/robots.txt")
    error_message = "The web server has a startup and a liveness check that do not depend on the API."
  }

  assert {
    condition = (can(regex("/dockerhub/clamav/clamav@sha256:[0-9a-f]{64}$", google_cloud_run_v2_service.worker.template[0].containers[1].image))
    && can(regex("@sha256:[0-9a-f]{64}$", google_cloud_run_v2_service.api.template[0].containers[0].image)))
    error_message = "The ClamAV sidecar and the placeholder image are named by digest, never by a tag that can be moved."
  }
}

run "pgaudit_never_records_data_statements" {
  command = plan

  variables {
    sql_pgaudit_log = "role,ddl,write"
  }

  expect_failures = [var.sql_pgaudit_log]
}

run "client_secret_is_encrypted_with_sebs_key" {
  command = plan

  variables {
    entra_client_secret_mode = true
  }

  assert {
    condition     = google_secret_manager_secret.entra_client_secret[0].replication[0].user_managed[0].replicas[0].customer_managed_encryption[0].kms_key_name == "projects/seb-cw-test/locations/europe-north1/keyRings/cw-test/cryptoKeys/secrets"
    error_message = "Where an Entra ID client secret exists, it is encrypted with SEB's own key."
  }

  assert {
    condition = one([for e in google_cloud_run_v2_service.api.template[0].containers[0].env :
    e.value_source[0].secret_key_ref[0].version if e.name == "ENTRA_CLIENT_SECRET"]) == "1"
    error_message = "The API reads a numbered version of the Entra ID client secret, never latest."
  }
}

run "siem_sink_carries_every_audit_log" {
  command = plan

  variables {
    siem_sink_destination = "pubsub.googleapis.com/projects/seb-siem/topics/compliance-watch-audit"
  }

  assert {
    condition     = google_logging_project_sink.siem[0].destination == "pubsub.googleapis.com/projects/seb-siem/topics/compliance-watch-audit" && google_logging_project_sink.siem[0].filter == google_logging_project_sink.audit.filter && length(google_logging_project_sink.siem[0].exclusions) == 0
    error_message = "The SIEM sink sends what the audit bucket gets, to the destination SEB named."
  }
}

run "audit_logs_always_cover_the_data_stores" {
  command = plan

  variables {
    audit_data_access_services = ["cloudkms.googleapis.com"]
  }

  expect_failures = [var.audit_data_access_services]
}

run "audit_logs_are_kept_at_least_a_month" {
  command = plan

  variables {
    audit_log_retention_days = 7
  }

  expect_failures = [var.audit_log_retention_days]
}

run "alerts_notify_the_channels_seb_names" {
  command = plan

  variables {
    alert_notification_channels = ["projects/seb-cw-test/notificationChannels/1234567890"]
  }

  assert {
    condition = alltrue([
      for p in concat(values(google_monitoring_alert_policy.error_log), values(google_monitoring_alert_policy.sql), [google_monitoring_alert_policy.uptime]) :
      p.notification_channels == tolist(["projects/seb-cw-test/notificationChannels/1234567890"])
    ])
    error_message = "Every alert notifies the channels SEB names."
  }
}

run "register_hosts_are_plain_host_names" {
  command = plan

  variables {
    register_hosts = ["*.gleif.org"]
  }

  expect_failures = [var.register_hosts]
}

run "only_the_worker_reaches_the_mail_relay" {
  command = plan

  variables {
    smtp_relay_cidrs     = ["10.1.2.3/32"]
    smtp_port            = 587
    private_ranges_extra = ["100.64.0.0/10"]
  }

  assert {
    condition = (google_compute_firewall.worker_allow_smtp[0].direction == "EGRESS"
      && google_compute_firewall.worker_allow_smtp[0].source_ranges == toset([var.worker_subnet_cidr])
      && google_compute_firewall.worker_allow_smtp[0].destination_ranges == toset(["10.1.2.3/32"])
      && one(google_compute_firewall.worker_allow_smtp[0].allow).protocol == "tcp"
    && one(google_compute_firewall.worker_allow_smtp[0].allow).ports == tolist(["587"]))
    error_message = "Only the worker's subnet reaches the mail relay, on the relay's port."
  }

  assert {
    condition     = google_compute_firewall.run_deny_private.destination_ranges == toset(["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10"])
    error_message = "Extra ranges add to the three private ranges and never replace them."
  }
}

run "mail_relay_is_a_few_addresses_not_a_network" {
  command = plan

  variables {
    smtp_relay_cidrs = ["10.0.0.0/8"]
  }

  expect_failures = [var.smtp_relay_cidrs]
}

run "migrator_secret_is_never_read_as_latest" {
  command = plan

  variables {
    migrator_secret_version = "latest"
  }

  expect_failures = [var.migrator_secret_version]
}

run "client_secret_is_never_read_as_latest" {
  command = plan

  variables {
    entra_client_secret_mode    = true
    entra_client_secret_version = "latest"
  }

  expect_failures = [var.entra_client_secret_version]
}

run "a_deleted_file_can_be_brought_back_for_a_week_at_least" {
  command = plan

  variables {
    evidence_noncurrent_days = 1
  }

  expect_failures = [var.evidence_noncurrent_days]
}

run "the_worker_is_told_where_each_agent_runs" {
  command = plan

  variables {
    agent_runtime_resources = {
      "watch-sweeper"     = "projects/123456789/locations/europe-west4/reasoningEngines/111"
      "library-confirmer" = "projects/123456789/locations/europe-west4/reasoningEngines/222"
    }
  }

  assert {
    condition = one([for e in google_cloud_run_v2_service.worker.template[0].containers[0].env : e.value if e.name == "AGENT_RUNTIME_RESOURCES"
    ]) == "library-confirmer=projects/123456789/locations/europe-west4/reasoningEngines/222;watch-sweeper=projects/123456789/locations/europe-west4/reasoningEngines/111"
    error_message = "The worker reads each deployed agent's resource name in the form the app parses."
  }
}

run "an_agent_runs_in_the_agents_region_only" {
  command = plan

  variables {
    agent_runtime_resources = {
      "watch-sweeper" = "projects/123456789/locations/us-central1/reasoningEngines/111"
    }
  }

  expect_failures = [var.agent_runtime_resources]
}

run "the_scanner_image_is_named_by_digest" {
  command = plan

  variables {
    clamav_image = "clamav/clamav:1.5.5"
  }

  expect_failures = [var.clamav_image]
}
