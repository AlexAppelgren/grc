# Cloud Run: services api, worker and web, and the jobs migrate, file-library-baseline and reindex-library. All
# ingress is internal (the internal load balancer, or this VPC); all egress goes through the VPC
# (Direct VPC egress, all traffic). From there the egress proxy is the only way to a host
# that is not Google's. Google's own APIs and services are reached direct, through Private
# Google Access, and that path has no allowlist (network.tf; README.md, "Known gaps").
#
# Terraform owns everything but the image and the traffic split: the deploy workflow
# (.github/workflows/deploy-gcp.yml) sets the image and moves the traffic, and Terraform
# ignores the image afterwards. It does not declare `traffic`, which the provider then
# leaves as the service has it (VERIFICATION.md).

locals {
  # Every variable Platform/Settings.cs reads is set here, so the set a deployed process
  # runs on is read here and not inferred; a plan test reads Settings.cs and holds this to
  # it. Three names are left out on purpose: APP_VERSION is baked into the image by the
  # deploy (backend-dotnet/Dockerfile), LOCAL_STORAGE_PATH is refused by production, and
  # ENTRA_AUTHORITY is the test provider's address, for E2E only. ENTRA_CLIENT_SECRET is
  # set on the API from Secret Manager, and only in client secret mode. The modules' own
  # settings (Modules/*/...Settings.cs) are not listed: they run on the defaults in the
  # code unless settings_overrides names them.
  #
  # The tunable ones, each with the default Settings.cs has. settings_overrides may change
  # these.
  setting_defaults = {
    DB_POOL_MAX_SIZE           = "30" # per process; README.md, "Database connections"
    STEP_UP_FRESHNESS_MINUTES  = "5"
    SESSION_IDLE_MINUTES       = "30"
    SESSION_ABSOLUTE_HOURS     = "10"
    FORWARDED_TRUSTED_NETWORKS = "" # empty on Cloud Run: the only peer is Google's front end (Settings.cs)
    REQUEST_BODY_MAX_BYTES     = "2097152"
    API_BUDGET_MS              = "250"
    PAGE_SIZE_DEFAULT          = "20"
    PAGE_SIZE_MAX              = "100"
    FEEDBACK_PER_HOUR          = "20"
    OUTBOX_MAX_ATTEMPTS        = "10"
    OUTBOX_RETRY_BACKOFF_S     = "60"
    OUTBOX_CONCURRENCY         = "4"
    WORKER_ERROR_WAIT_SECONDS  = "10"
    EMBEDDING_DIMENSIONS       = "1024"
    EMBEDDING_TIMEOUT_MS       = "10000"
    SCANNER_PORT               = "3310"
    SCANNER_TIMEOUT_SECONDS    = "60"
  }

  # The ones Terraform derives from a variable or a resource, and the production switches.
  # settings_overrides never changes these: its validation refuses them, and they are
  # merged last.
  derived_settings = {
    CW_ENVIRONMENT             = var.cw_environment
    APP_BASE_URL               = local.app_url
    DB_IAM_AUTH                = "true"
    DB_SERVER_CA               = join("", data.google_sql_ca_certs.db.certs[*].cert)
    ENTRA_TENANT_ID            = var.entra_tenant_id
    ENTRA_CLIENT_ID            = var.entra_client_id
    ENTRA_FEDERATED_CREDENTIAL = var.entra_client_secret_mode ? "false" : "true"
    ENTRA_API_AUDIENCE         = local.entra_api_audience
    STEP_UP_AUTH_CONTEXT       = var.step_up_auth_context
    MACHINE_AUDIENCE           = local.machine_audience
    MOCK_ADAPTERS              = "false"
    E2E_MODE                   = "false"
    GCP_PROJECT                = var.project_id
    GEMINI_LOCATION            = var.gemini_location
    GEMINI_MODEL               = var.gemini_model
    EMBEDDING_MODEL            = var.embedding_model
    STORAGE_BUCKET             = google_storage_bucket.evidence.name
    SCANNER_HOST               = ""
    SMTP_HOST                  = var.smtp_host
    SMTP_PORT                  = tostring(var.smtp_port)
    MAIL_FROM                  = var.mail_from
    DATA_PROTECTION_KMS_KEY    = google_kms_crypto_key.data_protection.id
    # Not used by api or worker (only the migrate job migrates); named without a password
    # so no process but the job ever holds the migrator's credentials.
    MIGRATOR_DATABASE_URL = "postgres://cw_migrator@${local.db_host}:5432/${google_sql_database.app.name}"
    # The source gateway (ADR 0077): the hosts a fetch may name, the same list the proxy's
    # regulator rule allows, and the proxy the fetcher's own client is bound to. The API
    # reads the list to refuse an address before anything is queued; only the worker fetches.
    FETCH_ALLOWED_HOSTS = join(",", var.regulator_hosts)
    EGRESS_PROXY_URL    = local.egress_proxy_url
    # Where the worker starts each agent's run: "key=resource" pairs separated by ";"
    # (Modules/Agents/AgentsSettings.cs). Empty until the agents are deployed.
    AGENT_RUNTIME_RESOURCES = join(";", [for k in sort(keys(var.agent_runtime_resources)) : "${k}=${var.agent_runtime_resources[k]}"])
    # The explicit egress proxy, for every client that reads the environment. The hosts in
    # NO_PROXY are the Google APIs the app calls, which Private Google Access serves, and
    # the app's own addresses. No wildcard for run.app is among them: nothing the API or
    # the worker calls is there, so a request to a run.app address goes to the proxy, which
    # refuses it. This binds a client that honours the setting, not a process that was
    # taken over (network.tf).
    HTTPS_PROXY = local.egress_proxy_url
    NO_PROXY = join(",", [
      "localhost", "127.0.0.1", "169.254.169.254", "metadata.google.internal",
      "www.googleapis.com", "oauth2.googleapis.com", "sts.googleapis.com", "iamcredentials.googleapis.com",
      "storage.googleapis.com", "cloudkms.googleapis.com", "logging.googleapis.com",
      "${var.region}-aiplatform.googleapis.com", "${var.agent_region}-aiplatform.googleapis.com",
      var.app_host, local.db_host,
    ])
  }

  # What settings_overrides may not name, in upper case: every derived setting, the names
  # set per process below or left out on purpose above, and the proxy variables a client
  # reads under another name.
  settings_not_overridable = concat(keys(local.derived_settings), [
    "DATABASE_URL", "APP_VERSION", "LOCAL_STORAGE_PATH", "ENTRA_AUTHORITY", "ENTRA_CLIENT_SECRET",
    "HTTP_PROXY", "ALL_PROXY",
  ])

  app_settings = merge(local.setting_defaults, var.settings_overrides, local.derived_settings)

  entra_api_audience = var.entra_api_audience != "" ? var.entra_api_audience : "api://${var.entra_client_id}"
  # What an agent's Google ID token must name as audience (machine sign-in).
  machine_audience = "${local.app_url}/api"

  env = {
    api    = merge(local.app_settings, { DATABASE_URL = local.database_url["api"] })
    worker = merge(local.app_settings, { DATABASE_URL = local.database_url["worker"], SCANNER_HOST = "127.0.0.1" })
    # The migrate command reads the same settings (Settings.Load runs its boot guards first)
    # and connects only as cw_migrator, with the password in its secret (database.tf);
    # DATABASE_URL is not read by it.
    migrate = merge(local.app_settings, { DB_IAM_AUTH = "false" })
    # Files the library baseline as proposals: the worker's account and database user, as
    # Django's command ran as the app role, so it reaches the library only through proposals.
    baseline = merge(local.app_settings, { DATABASE_URL = local.database_url["worker"] })
  }

  # The API's and the jobs' subnet. The worker and the web server each have their own.
  vpc_egress = {
    network    = google_compute_network.vpc.id
    subnetwork = google_compute_subnetwork.run.id
  }
}

resource "google_secret_manager_secret" "entra_client_secret" {
  count     = var.entra_client_secret_mode ? 1 : 0
  secret_id = "cw-entra-client-secret"
  labels    = local.labels
  replication {
    user_managed {
      replicas {
        location = var.region
        customer_managed_encryption {
          kms_key_name = google_kms_crypto_key.secrets.id
        }
      }
    }
  }
  depends_on = [google_kms_crypto_key_iam_member.secrets_agent]
}

resource "google_secret_manager_secret_iam_member" "entra_client_secret" {
  count     = var.entra_client_secret_mode ? 1 : 0
  secret_id = google_secret_manager_secret.entra_client_secret[0].id
  role      = "roles/secretmanager.secretAccessor"
  member    = google_service_account.run["api"].member
}

# ------------------------------------------------------------------------------- api

resource "google_cloud_run_v2_service" "api" {
  name                 = "api"
  location             = var.region
  ingress              = "INGRESS_TRAFFIC_INTERNAL_ONLY"
  invoker_iam_disabled = true # people's sessions and agents' tokens are checked by the app; the network boundary is ingress
  deletion_protection  = var.deletion_protection
  labels               = local.labels

  template {
    service_account                  = google_service_account.run["api"].email
    max_instance_request_concurrency = 80
    timeout                          = "300s"
    scaling {
      min_instance_count = 1
      max_instance_count = var.api_max_instances
    }
    vpc_access {
      egress = "ALL_TRAFFIC"
      network_interfaces {
        network    = local.vpc_egress.network
        subnetwork = local.vpc_egress.subnetwork
      }
    }
    containers {
      image = var.bootstrap_image
      args  = ["api"]
      resources {
        limits = { cpu = "2", memory = "2Gi" }
      }
      dynamic "env" {
        for_each = local.env.api
        content {
          name  = env.key
          value = env.value
        }
      }
      dynamic "env" {
        for_each = var.entra_client_secret_mode ? [1] : []
        content {
          name = "ENTRA_CLIENT_SECRET"
          value_source {
            secret_key_ref {
              secret  = google_secret_manager_secret.entra_client_secret[0].secret_id
              version = var.entra_client_secret_version
            }
          }
        }
      }
      startup_probe {
        http_get {
          path = "/health/"
        }
        period_seconds    = 5
        failure_threshold = 24
      }
      # Liveness asks the process only (/live/ does not touch the database). /health/ does,
      # so as a liveness check it restarted every instance whenever the database was slow
      # or full, which made the outage longer.
      liveness_probe {
        http_get {
          path = "/live/"
        }
        period_seconds = 30
      }
    }
  }

  lifecycle {
    ignore_changes = [template[0].containers[0].image, client, client_version]
  }
  depends_on = [google_project_iam_member.sql, google_kms_crypto_key_iam_member.data_protection_api]
}

# ---------------------------------------------------------------------------- worker

# The outbox dispatcher and the scheduler run as loops, so CPU stays allocated and one
# instance is always up. Several instances are safe (SKIP LOCKED, per-job advisory locks).
# ClamAV runs beside it as a sidecar on 127.0.0.1:3310: Cloud Run services take HTTP only,
# so clamd's TCP protocol cannot be a service of its own (VERIFICATION.md).
resource "google_cloud_run_v2_service" "worker" {
  name                = "worker"
  location            = var.region
  ingress             = "INGRESS_TRAFFIC_INTERNAL_ONLY"
  deletion_protection = var.deletion_protection
  labels              = local.labels

  template {
    service_account = google_service_account.run["worker"].email
    scaling {
      min_instance_count = 1
      max_instance_count = 2
    }
    vpc_access {
      egress = "ALL_TRAFFIC"
      network_interfaces {
        network    = google_compute_network.vpc.id
        subnetwork = google_compute_subnetwork.worker.id # its own, so the proxy knows the worker (egress.tf)
      }
    }
    containers {
      name  = "worker"
      image = var.bootstrap_image
      args  = ["worker"]
      resources {
        limits   = { cpu = "1", memory = "1Gi" }
        cpu_idle = false
      }
      ports {
        container_port = 8080
      }
      dynamic "env" {
        for_each = local.env.worker
        content {
          name  = env.key
          value = env.value
        }
      }
      startup_probe {
        http_get {
          path = "/health/"
        }
        period_seconds    = 5
        failure_threshold = 24
      }
      liveness_probe {
        http_get {
          path = "/live/" # the process only, as for the API
        }
        period_seconds = 30
      }
    }
    containers {
      name  = "clamav"
      image = local.clamav_image
      resources {
        limits = { cpu = "1", memory = "3Gi" }
      }
      # freshclam fetches signatures through the egress proxy (database.clamav.net is allowed);
      # libcurl reads the lowercase name.
      env {
        name  = "https_proxy"
        value = local.egress_proxy_url
      }
      # The first signature download takes minutes; clamd answers only once it has them.
      startup_probe {
        tcp_socket {
          port = 3310
        }
        period_seconds    = 10
        failure_threshold = 60
      }
    }
  }

  lifecycle {
    ignore_changes = [template[0].containers[0].image, client, client_version]
  }
  depends_on = [google_project_iam_member.sql]
}

# ------------------------------------------------------------------------------- web

resource "google_cloud_run_v2_service" "web" {
  name                 = "web"
  location             = var.region
  ingress              = "INGRESS_TRAFFIC_INTERNAL_ONLY"
  invoker_iam_disabled = true # browsers reach it through the internal load balancer
  deletion_protection  = var.deletion_protection
  labels               = local.labels

  template {
    service_account = google_service_account.run["web"].email
    scaling {
      min_instance_count = 1
      max_instance_count = var.web_max_instances
    }
    # The Next server passes /api calls on to the API's run.app address (API_INTERNAL_URL,
    # built into the image), which only answers traffic from this VPC. That address is
    # Google's, reached through Private Google Access, so the web server's subnet needs no
    # private address at all: the firewall denies it every one, the database and the egress
    # proxy included (network.tf).
    vpc_access {
      egress = "ALL_TRAFFIC"
      network_interfaces {
        network    = google_compute_network.vpc.id
        subnetwork = google_compute_subnetwork.web.id
      }
    }
    containers {
      image = var.bootstrap_image
      ports {
        container_port = 3000
      }
      resources {
        limits = { cpu = "1", memory = "1Gi" }
      }
      # /robots.txt is a file the Next server answers itself, without the API, so the web
      # server's health does not hang on the API's.
      startup_probe {
        http_get {
          path = "/robots.txt"
        }
        period_seconds    = 5
        failure_threshold = 24
      }
      liveness_probe {
        http_get {
          path = "/robots.txt"
        }
        period_seconds = 30
      }
    }
  }

  lifecycle {
    ignore_changes = [template[0].containers[0].image, client, client_version]
  }
}

# ---------------------------------------------------------------------------- migrate

resource "google_cloud_run_v2_job" "migrate" {
  name                = "migrate"
  location            = var.region
  deletion_protection = var.deletion_protection
  labels              = local.labels

  template {
    task_count = 1
    template {
      service_account = google_service_account.run["migrate"].email
      max_retries     = 0 # a failed migration is read by a person, never retried blind
      timeout         = "1800s"
      vpc_access {
        egress = "ALL_TRAFFIC"
        network_interfaces {
          network    = local.vpc_egress.network
          subnetwork = local.vpc_egress.subnetwork
        }
      }
      containers {
        image = var.bootstrap_image
        args  = ["migrate"]
        resources {
          limits = { cpu = "1", memory = "1Gi" }
        }
        dynamic "env" {
          for_each = { for k, v in local.env.migrate : k => v if k != "MIGRATOR_DATABASE_URL" }
          content {
            name  = env.key
            value = env.value
          }
        }
        env {
          name = "MIGRATOR_DATABASE_URL"
          value_source {
            secret_key_ref {
              secret  = google_secret_manager_secret.migrator_database_url.secret_id
              version = var.migrator_secret_version
            }
          }
        }
      }
    }
  }

  lifecycle {
    ignore_changes = [template[0].template[0].containers[0].image, client, client_version]
  }
  depends_on = [google_secret_manager_secret_iam_member.migrator_url]
}

# ---------------------------------------------------------------------- file-library-baseline

# Files the library baseline (backend/apps/library/baseline, baked into the image) as proposals
# of the agent library-baseline, ADR 0065. Each is approved by a second, independent
# principal, never by this job. The deploy gives the job the new image and never runs it: a
# person executes it, first with --dry-run, and again after each round of approvals
# (README.md, step 8). It runs as the worker's account and database user, on the API's
# subnet, and calls nothing outside the database.
resource "google_cloud_run_v2_job" "file_library_baseline" {
  name                = "file-library-baseline"
  location            = var.region
  deletion_protection = var.deletion_protection
  labels              = local.labels

  template {
    task_count = 1
    template {
      service_account = google_service_account.run["worker"].email
      max_retries     = 0 # a refused or failed filing is read by a person; a rerun files only what is due
      timeout         = "3600s"
      vpc_access {
        egress = "ALL_TRAFFIC"
        network_interfaces {
          network    = local.vpc_egress.network
          subnetwork = local.vpc_egress.subnetwork
        }
      }
      containers {
        image = var.bootstrap_image
        args  = ["file-library-baseline"]
        resources {
          limits = { cpu = "1", memory = "1Gi" }
        }
        dynamic "env" {
          for_each = local.env.baseline
          content {
            name  = env.key
            value = env.value
          }
        }
      }
    }
  }

  lifecycle {
    ignore_changes = [template[0].template[0].containers[0].image, client, client_version]
  }
  depends_on = [google_project_iam_member.sql]
}

# ---------------------------------------------------------------------- reindex-library

# Rebuilds the search index from the library (search chunks only; the worker then embeds what
# it owes). An approval moves the index in its own transaction, so this is for the cases the
# index and the library can differ: after a seed, or a change to how a chunk is built.
# Never run by the deploy: a person executes it (README.md). It runs as the worker's account
# and database user and needs no way out.
resource "google_cloud_run_v2_job" "reindex_library" {
  name                = "reindex-library"
  location            = var.region
  deletion_protection = var.deletion_protection
  labels              = local.labels

  template {
    task_count = 1
    template {
      service_account = google_service_account.run["worker"].email
      max_retries     = 0 # a rebuild that failed is read by a person; a rerun starts over
      timeout         = "3600s"
      vpc_access {
        egress = "ALL_TRAFFIC"
        network_interfaces {
          network    = local.vpc_egress.network
          subnetwork = local.vpc_egress.subnetwork
        }
      }
      containers {
        image = var.bootstrap_image
        args  = ["reindex-library"]
        resources {
          limits = { cpu = "1", memory = "1Gi" }
        }
        dynamic "env" {
          for_each = local.env.baseline
          content {
            name  = env.key
            value = env.value
          }
        }
      }
    }
  }

  lifecycle {
    ignore_changes = [template[0].template[0].containers[0].image, client, client_version]
  }
  depends_on = [google_project_iam_member.sql]
}
