# One project per environment: every name below is unique within the project, and the
# environment name is a label, so a test and a production stack never share a project.

variable "project_id" {
  description = "The GCP project this environment lives in."
  type        = string
}

variable "environment" {
  description = "The environment's name, used in labels and the database instance name, for example test or prod."
  type        = string
  validation {
    condition     = can(regex("^[a-z][a-z0-9-]{1,14}$", var.environment))
    error_message = "environment is 2 to 15 lowercase letters, digits or hyphens, starting with a letter."
  }
}

variable "region" {
  description = "Where the app, its database, its files and its egress proxy run. Finland (europe-north1) or Stockholm (europe-north2)."
  type        = string
  default     = "europe-north1"
  validation {
    condition     = contains(["europe-north1", "europe-north2"], var.region)
    error_message = "region is europe-north1 or europe-north2."
  }
}

variable "agent_region" {
  description = "Where the agents run on Agent Runtime. Agent Runtime is not offered in the Nordic regions (VERIFICATION.md), so this is an EU region of SEB's choosing."
  type        = string
  default     = "europe-west4"
  validation {
    condition     = contains(["europe-west1", "europe-west3", "europe-west4", "europe-west8", "europe-southwest1"], var.agent_region)
    error_message = "agent_region is an EU region where Agent Runtime runs: europe-west1, europe-west3, europe-west4, europe-west8 or europe-southwest1."
  }
}

variable "cw_environment" {
  description = "CW_ENVIRONMENT for the app: production refuses mocks, E2E mode and missing identity settings. test allows the mock adapters."
  type        = string
  default     = "production"
  validation {
    condition     = contains(["test", "production"], var.cw_environment)
    error_message = "cw_environment is test or production."
  }
}

variable "app_host" {
  description = "The internal host name people open, for example compliance.example.internal. SEB's DNS resolves it to the internal load balancer."
  type        = string
}

variable "certificate_manager_certificate" {
  description = "The regional Certificate Manager certificate for app_host, in region, as projects/P/locations/REGION/certificates/NAME. SEB issues it from its internal CA (or from Certificate Authority Service) and uploads it; Terraform never holds the private key."
  type        = string
}

# ------------------------------------------------------------------------- Entra ID

variable "entra_tenant_id" {
  description = "SEB's Entra ID tenant (directory) id."
  type        = string
}

variable "entra_client_id" {
  description = "The application (client) id of the Compliance Watch app registration (ENTRA.md)."
  type        = string
}

variable "entra_api_audience" {
  description = "The Application ID URI that tokens from integrations and people's tools name as audience. Empty means api://<entra_client_id>."
  type        = string
  default     = ""
}

variable "entra_client_secret_mode" {
  description = "false (the default): the API signs in to Entra ID with its Google identity through the federated credential and no secret exists. true: a client secret in Secret Manager is used instead, which SEB adds as the secret's first version."
  type        = bool
  default     = false
}

variable "entra_client_secret_version" {
  description = "The version of the Entra client secret the API reads, as a number. Used only when entra_client_secret_mode is true. Never \"latest\": a new version is taken up when this number changes and the plan is applied, so a secret added by mistake or by someone else does not reach a starting instance unseen."
  type        = string
  default     = "1"
  validation {
    condition     = can(regex("^[1-9][0-9]*$", var.entra_client_secret_version))
    error_message = "entra_client_secret_version is a version number such as 1, never latest."
  }
}

variable "step_up_auth_context" {
  description = "The Conditional Access authentication context id (c1 to c99) a step-up must satisfy (STEP_UP_AUTH_CONTEXT)."
  type        = string
  default     = "c1"
  validation {
    condition     = can(regex("^c([1-9]|[1-9][0-9])$", var.step_up_auth_context))
    error_message = "step_up_auth_context is c1 to c99."
  }
}

# --------------------------------------------------------------------- mail and models

# In production the worker refuses to start without SMTP_HOST and MAIL_FROM
# (Platform/Settings.cs, GuardProcess). A plan that leaves either empty is refused here, so
# the gap is found before a deploy and not by the worker's first revision failing.
variable "smtp_host" {
  description = "SEB's SMTP relay, reached over the private connection. Required when cw_environment is production: the worker does not start without it."
  type        = string
  default     = ""
  validation {
    condition     = var.cw_environment != "production" || var.smtp_host != ""
    error_message = "Set smtp_host: in production the worker refuses to start without SMTP_HOST, and a deploy would fail on it."
  }
}

variable "smtp_relay_cidrs" {
  description = "The addresses of SEB's SMTP relay, as CIDR ranges (a single address is a /32). The firewall lets the worker's subnet reach them on smtp_port and nothing else in SEB's network. Empty until SEB names the relay; the worker then cannot send mail."
  type        = list(string)
  default     = []
  validation {
    condition     = alltrue([for r in var.smtp_relay_cidrs : can(cidrhost(r, 0)) && tonumber(split("/", r)[1]) >= 24])
    error_message = "Each entry of smtp_relay_cidrs is an IPv4 range of /24 or smaller, such as 10.1.2.3/32: a wider range would open more of SEB's network than a mail relay needs."
  }
}

variable "smtp_port" {
  description = "The SMTP relay's port."
  type        = number
  default     = 25
}

variable "mail_from" {
  description = "The sender address of the app's mail. Required when cw_environment is production: the worker does not start without it."
  type        = string
  default     = ""
  validation {
    condition     = var.cw_environment != "production" || var.mail_from != ""
    error_message = "Set mail_from: in production the worker refuses to start without MAIL_FROM, and a deploy would fail on it."
  }
}

variable "gemini_location" {
  description = "Where Gemini is called. eu is the EU multi-region: processing stays in the EU. No other value is taken: the egress proxy's list names the EU endpoint's host (egress.tf), and a model call to any other host would be refused."
  type        = string
  default     = "eu"
  validation {
    condition     = var.gemini_location == "eu"
    error_message = "gemini_location is eu: the egress proxy allows the EU multi-region endpoint and no other."
  }
}

variable "gemini_model" {
  description = "The Gemini model the API and the worker call. The default is the newest Pro model offered in the EU multi-region on 2026-12-15; gemini-3.1-pro is offered on the global endpoint only (VERIFICATION.md)."
  type        = string
  default     = "gemini-2.5-pro"
}

variable "embedding_model" {
  description = "The embedding model."
  type        = string
  default     = "gemini-embedding-001"
}

variable "agent_model" {
  description = "The Gemini model the agents on Agent Runtime call."
  type        = string
  default     = "gemini-2.5-pro"
}

variable "agent_runtime_resources" {
  description = "Where each agent runs on Agent Runtime: agent key => the resource name agents-adk/deploy.py prints, such as projects/123456789/locations/europe-west4/reasoningEngines/1234567890. The worker starts an agent's run there (AGENT_RUNTIME_RESOURCES). Empty until the agents are deployed (README.md step 7); an agent without an entry fails its run as not started. An entry must be in agent_region, so that a run cannot be sent to an agent somewhere else."
  type        = map(string)
  default     = {}
  validation {
    condition     = alltrue([for k in keys(var.agent_runtime_resources) : contains(["watch-sweeper", "library-confirmer", "scope-researcher"], k)])
    error_message = "The keys of agent_runtime_resources are the agents' keys: watch-sweeper, library-confirmer, scope-researcher."
  }
  validation {
    condition     = alltrue([for v in values(var.agent_runtime_resources) : can(regex("^projects/[a-z0-9-]+/locations/${var.agent_region}/reasoningEngines/[0-9]+$", v))])
    error_message = "Each value of agent_runtime_resources is projects/<project>/locations/<agent_region>/reasoningEngines/<id>, as deploy.py prints it."
  }
}

variable "settings_overrides" {
  description = "Values for the app's tunable settings (Platform/Settings.cs and the modules' own settings), merged over the defaults in run.tf, for example { SESSION_IDLE_MINUTES = \"20\" }. A setting Terraform derives from a variable or a resource (run.tf, derived_settings) is refused here: change its variable instead."
  type        = map(string)
  default     = {}
  validation {
    condition     = length(setintersection([for k in keys(var.settings_overrides) : upper(k)], local.settings_not_overridable)) == 0
    error_message = "settings_overrides names a setting Terraform derives (the environment, the database, Entra ID, the proxy, the hosts, the keys, the production switches). Change the variable it comes from; these are never overridden."
  }
}

# ----------------------------------------------------------------------------- network

variable "run_subnet_cidr" {
  description = "The subnet the API's and the jobs' Direct VPC egress takes its addresses from."
  type        = string
  default     = "10.20.0.0/24"
}

variable "worker_subnet_cidr" {
  description = "The subnet the worker's Direct VPC egress takes its addresses from, apart from the other services so the egress proxy can allow regulator sites to the worker alone. /26 or larger."
  type        = string
  default     = "10.20.1.0/26"
  validation {
    condition     = can(cidrhost(var.worker_subnet_cidr, 0)) && tonumber(split("/", var.worker_subnet_cidr)[1]) <= 26
    error_message = "worker_subnet_cidr must be an IPv4 range of /26 or larger: Cloud Run reserves addresses in blocks of 16."
  }
}

variable "web_subnet_cidr" {
  description = "The subnet the web server's Direct VPC egress takes its addresses from, apart from the API's so the firewall can deny it every private address: it calls the API on its run.app address and needs neither the database nor the egress proxy. /26 or larger."
  type        = string
  default     = "10.20.1.64/26"
  validation {
    condition     = can(cidrhost(var.web_subnet_cidr, 0)) && tonumber(split("/", var.web_subnet_cidr)[1]) <= 26
    error_message = "web_subnet_cidr must be an IPv4 range of /26 or larger (VERIFICATION.md, Direct VPC egress)."
  }
}

variable "frontend_subnet_cidr" {
  description = "The subnet of the internal load balancer's address and the egress proxy's address."
  type        = string
  default     = "10.20.2.0/28"
}

variable "proxy_only_subnet_cidr" {
  description = "The proxy-only subnet shared by the internal load balancer and the egress proxy in region."
  type        = string
  default     = "10.20.4.0/23"
}

variable "agent_attachment_cidr" {
  description = "The subnet in agent_region the agents' Private Service Connect interfaces take their addresses from."
  type        = string
  default     = "10.20.3.0/28"
}

variable "private_services_cidr" {
  description = "The range reserved for Cloud SQL's private IP (private services access)."
  type        = string
  default     = "10.20.16.0/20"
}

variable "private_ranges_extra" {
  description = "Ranges of SEB's own network outside 10.0.0.0/8, 172.16.0.0/12 and 192.168.0.0/16 that the Cloud Run subnets must not reach either. The three private ranges are always denied; this list only adds to them."
  type        = list(string)
  default     = []
  validation {
    condition     = alltrue([for r in var.private_ranges_extra : can(cidrhost(r, 0))])
    error_message = "Each entry of private_ranges_extra is an IPv4 range in CIDR form, such as 100.64.0.0/10."
  }
}

variable "regulator_hosts" {
  description = "The hosts the source gateway may fetch for the agents: plain host names, no wildcard, path or port. One list feeds both checks: the app's FETCH_ALLOWED_HOSTS and the Secure Web Proxy URL list. The default is every host the library baseline's registered sources name (backend/apps/library/baseline/sources.json)."
  type        = list(string)
  validation {
    condition     = alltrue([for h in var.regulator_hosts : can(regex("^([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\\.)+[a-z]([a-z0-9-]{0,61}[a-z0-9])?$", h))])
    error_message = "Each regulator host must be a plain lower-case host name such as www.fi.se: the app refuses to boot on anything else in FETCH_ALLOWED_HOSTS."
  }
  default = [
    "data.bka.gv.at", "e-seimas.lrs.lt", "eur-lex.europa.eu", "fedlex.data.admin.ch", "finance.ec.europa.eu",
    "likumi.lv", "lovdata.no", "wetten.overheid.nl", "www.afm.nl", "www.bafin.de", "www.bank.lv",
    "www.bankofengland.co.uk", "www.bundesbank.de", "www.dnb.nl", "www.e-tar.lt", "www.eba.europa.eu",
    "www.eestipank.ee", "www.eiopa.europa.eu", "www.esma.europa.eu", "www.fca.org.uk", "www.fi.ee", "www.fi.se",
    "www.finanssivalvonta.fi", "www.finanstilsynet.dk", "www.finanstilsynet.no", "www.finlex.fi", "www.finma.ch",
    "www.fma.gv.at", "www.gesetze-im-internet.de", "www.gov.uk", "www.imy.se", "www.lb.lt", "www.legislation.gov.uk",
    "www.oenb.at", "www.officielebekendmakingen.nl", "www.prarulebook.co.uk", "www.psr.org.uk", "www.recht.bund.de",
    "www.retsinformation.dk", "www.riigiteataja.ee", "www.riksdagen.se", "www.seco.admin.ch", "www.snb.ch",
    "www.vestnesis.lv",
  ]
}

variable "register_hosts" {
  description = "The hosts of the public registers the worker reads about SEB's own companies (the register lookup and the nightly re-check): GLEIF, Finansinspektionen's company register and the EBA's register. Plain host names, no wildcard, path or port. They must be the hosts of the app's REGISTERS_GLEIF_URL, REGISTERS_FI_URL and REGISTERS_EBA_URL; change both together. The source gateway does not use this list."
  type        = list(string)
  default     = ["api.gleif.org", "www.fi.se", "euclid.eba.europa.eu"]
  validation {
    condition     = alltrue([for h in var.register_hosts : can(regex("^([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\\.)+[a-z]([a-z0-9-]{0,61}[a-z0-9])?$", h))])
    error_message = "Each register host must be a plain lower-case host name such as api.gleif.org: no wildcard, scheme, path or port."
  }
}

# -------------------------------------------------------------------------- audit logs

variable "audit_data_access_services" {
  description = "The Google services whose Data Access audit logs are on (who read and wrote data, who read a secret, who used a key). The default is every service that holds SEB's data: the database (with its pgAudit entries), the buckets, the secrets, the keys and the models and agents."
  type        = list(string)
  default     = ["cloudsql.googleapis.com", "storage.googleapis.com", "secretmanager.googleapis.com", "cloudkms.googleapis.com", "aiplatform.googleapis.com"]
  validation {
    condition     = alltrue([for s in ["cloudsql.googleapis.com", "storage.googleapis.com", "secretmanager.googleapis.com"] : contains(var.audit_data_access_services, s)]) && alltrue([for s in var.audit_data_access_services : can(regex("^[a-z0-9-]+\\.googleapis\\.com$", s))])
    error_message = "audit_data_access_services lists service names such as storage.googleapis.com, and always holds the database, the buckets and the secrets."
  }
}

variable "audit_log_retention_days" {
  description = "How many days the audit log bucket keeps an entry. 30 to 3650 days (Cloud Logging itself takes 1 to 3650); the default is the 400 days Google keeps its own copy of the Admin Activity logs."
  type        = number
  default     = 400
  validation {
    condition     = var.audit_log_retention_days >= 30 && var.audit_log_retention_days <= 3650 && floor(var.audit_log_retention_days) == var.audit_log_retention_days
    error_message = "audit_log_retention_days is a whole number of days from 30 to 3650."
  }
}

variable "siem_sink_destination" {
  description = "Where the audit logs are also sent for SEB's SIEM, as a log sink destination: pubsub.googleapis.com/projects/P/topics/T, storage.googleapis.com/BUCKET, bigquery.googleapis.com/projects/P/datasets/D or logging.googleapis.com/projects/P/locations/L/buckets/B. Empty (the default) creates no such sink."
  type        = string
  default     = ""
  validation {
    condition     = var.siem_sink_destination == "" || can(regex("^(pubsub|storage|bigquery|logging)\\.googleapis\\.com/[A-Za-z0-9_./-]+$", var.siem_sink_destination))
    error_message = "siem_sink_destination is empty or a sink destination that starts with pubsub.googleapis.com/, storage.googleapis.com/, bigquery.googleapis.com/ or logging.googleapis.com/."
  }
}

# ------------------------------------------------------------------------------ alerts

variable "alert_notification_channels" {
  description = "The Cloud Monitoring notification channels every alert notifies, as projects/PROJECT/notificationChannels/ID. SEB creates them (an email group, a pager, a chat room). Empty (the default): an alert still opens an incident in Cloud Monitoring, and nobody is notified."
  type        = list(string)
  default     = []
  validation {
    condition     = alltrue([for c in var.alert_notification_channels : can(regex("^projects/[a-z0-9-]+/notificationChannels/[0-9]+$", c))])
    error_message = "Each notification channel is named as projects/PROJECT/notificationChannels/ID."
  }
}

variable "alert_error_log_minutes" {
  description = "The least number of minutes between two notifications of an alert that matches log entries: an error in the API's or the worker's log, a request the egress proxy refused, a connection the agents' firewall denied."
  type        = number
  default     = 5
  validation {
    condition     = var.alert_error_log_minutes >= 1 && var.alert_error_log_minutes <= 1440 && floor(var.alert_error_log_minutes) == var.alert_error_log_minutes
    error_message = "alert_error_log_minutes is a whole number of minutes from 1 to 1440."
  }
}

variable "alert_window_minutes" {
  description = "How many minutes a database threshold or the API's share of failed requests must stay crossed, or the uptime check must keep failing, before the alert opens."
  type        = number
  default     = 5
  validation {
    condition     = var.alert_window_minutes >= 1 && var.alert_window_minutes <= 60 && floor(var.alert_window_minutes) == var.alert_window_minutes
    error_message = "alert_window_minutes is a whole number of minutes from 1 to 60."
  }
}

variable "alert_sql_cpu_utilization" {
  description = "The share of the database's CPU, 0 to 1, above which the CPU alert opens."
  type        = number
  default     = 0.8
  validation {
    condition     = var.alert_sql_cpu_utilization > 0 && var.alert_sql_cpu_utilization < 1
    error_message = "alert_sql_cpu_utilization is a share between 0 and 1, for example 0.8."
  }
}

variable "alert_sql_disk_utilization" {
  description = "The share of the database's disk, 0 to 1, above which the disk alert opens."
  type        = number
  default     = 0.8
  validation {
    condition     = var.alert_sql_disk_utilization > 0 && var.alert_sql_disk_utilization < 1
    error_message = "alert_sql_disk_utilization is a share between 0 and 1, for example 0.8."
  }
}

variable "alert_api_error_ratio" {
  description = "The share of the requests to the API, 0 to 1, that the load balancer answered with a 5xx status, above which the API alert opens."
  type        = number
  default     = 0.1
  validation {
    condition     = var.alert_api_error_ratio > 0 && var.alert_api_error_ratio < 1
    error_message = "alert_api_error_ratio is a share between 0 and 1, for example 0.1."
  }
}

variable "alert_sql_connections" {
  description = "The number of database connections above which the connections alert opens. The default is 80 percent of the 400 connections Cloud SQL allows the default sql_tier (8 GB); change both together."
  type        = number
  default     = 320
  validation {
    condition     = var.alert_sql_connections >= 1 && floor(var.alert_sql_connections) == var.alert_sql_connections
    error_message = "alert_sql_connections is a whole number, 1 or more."
  }
}

variable "uptime_check_period_seconds" {
  description = "How often the uptime check asks the app, in seconds. Cloud Monitoring takes 60, 300, 600 or 900."
  type        = number
  default     = 60
  validation {
    condition     = contains([60, 300, 600, 900], var.uptime_check_period_seconds)
    error_message = "uptime_check_period_seconds is 60, 300, 600 or 900."
  }
}

# ---------------------------------------------------------------------- sizes and CI

variable "sql_tier" {
  description = "The Cloud SQL machine tier."
  type        = string
  default     = "db-custom-2-8192"
}

variable "migrator_secret_version" {
  description = "The version of the migrator's connection string the migrate job reads, as a number. Never \"latest\": after the password is rotated and a new version added, raise this number and apply, so the job runs on a version a person chose."
  type        = string
  default     = "1"
  validation {
    condition     = can(regex("^[1-9][0-9]*$", var.migrator_secret_version))
    error_message = "migrator_secret_version is a version number such as 1, never latest."
  }
}

variable "sql_pgaudit_log" {
  description = "The statement classes pgAudit records as Data Access audit logs (the pgaudit.log flag), comma-separated. The default records changes to roles and grants and to the schema. read, write and all are refused: they would put the text of data statements, which can hold content, in the logs."
  type        = string
  default     = "role,ddl"
  validation {
    condition     = length(var.sql_pgaudit_log) > 0 && alltrue([for c in split(",", var.sql_pgaudit_log) : contains(["role", "ddl", "function", "misc", "misc_set", "none"], c)])
    error_message = "sql_pgaudit_log is a comma-separated list of role, ddl, function, misc, misc_set or none, without spaces. read, write and all are refused."
  }
}

variable "sql_availability_type" {
  description = "REGIONAL (a standby in a second zone) or ZONAL."
  type        = string
  default     = "REGIONAL"
}

variable "api_max_instances" {
  description = "The most API instances Cloud Run starts."
  type        = number
  default     = 10
}

variable "web_max_instances" {
  description = "The most web instances Cloud Run starts."
  type        = number
  default     = 10
}

variable "bootstrap_image" {
  description = "The image the services and the jobs start with before the first deploy, named by digest. The deploy workflow replaces it; Terraform ignores the image afterwards. The default is Google's sample container as its tag latest stood on 2026-12-15. If Google has removed that digest by the time of a first apply, read the current one from the registry and set it here."
  type        = string
  default     = "us-docker.pkg.dev/cloudrun/container/hello@sha256:44bfcbb0d45a7e7354093bf16c66c8c3bc955151b5c7c6f52e1c19f008c4c8f6"
  validation {
    condition     = can(regex("@sha256:[0-9a-f]{64}$", var.bootstrap_image))
    error_message = "bootstrap_image names an image by digest (name@sha256:...): a tag can be moved to another image, a digest cannot."
  }
}

variable "clamav_image" {
  description = "The ClamAV image, pulled through the Docker Hub remote repository, named by digest. The default is clamav/clamav 1.5.5 (the digest of that tag's image index on Docker Hub, read 2026-12-15). To move to a new version, read the new tag's digest from Docker Hub and set it here."
  type        = string
  default     = "clamav/clamav@sha256:46eb6eaa5c37f92e472b9347090a5bb09f6d2ed57a0fce36af0843ddea98eddd"
  validation {
    condition     = can(regex("^clamav/clamav@sha256:[0-9a-f]{64}$", var.clamav_image))
    error_message = "clamav_image is clamav/clamav@sha256:<digest>: a tag can be moved to another image, a digest cannot."
  }
}

variable "evidence_noncurrent_days" {
  description = "How many days a deleted or replaced evidence file or export can still be brought back (a noncurrent object version). After that it is gone for good, which the retention purge relies on. Less than 7 leaves no time to notice a mistake."
  type        = number
  default     = 30
  validation {
    condition     = var.evidence_noncurrent_days >= 7 && var.evidence_noncurrent_days <= 365 && floor(var.evidence_noncurrent_days) == var.evidence_noncurrent_days
    error_message = "evidence_noncurrent_days is a whole number of days from 7 to 365."
  }
}

variable "agent_staging_days" {
  description = "How many days a staged agent bundle is kept, and how many days an overwritten bundle is kept after it was replaced."
  type        = number
  default     = 30
  validation {
    condition     = var.agent_staging_days >= 1 && floor(var.agent_staging_days) == var.agent_staging_days
    error_message = "agent_staging_days is a whole number of days, 1 or more."
  }
}

variable "github_repository" {
  description = "owner/name of the GitHub repository whose deploy workflow may push images and deploy (Workload Identity Federation). Empty creates no federation."
  type        = string
  default     = ""
}

variable "github_repository_id" {
  description = "The repository's numeric ID (GitHub API: repos/OWNER/REPO, field id). Names can be re-registered after a repository is deleted; the ID cannot, so the deploy identity is bound to it as well."
  type        = string
  default     = ""
  validation {
    condition     = var.github_repository == "" || can(regex("^[0-9]+$", var.github_repository_id))
    error_message = "Set github_repository_id (digits) whenever github_repository is set."
  }
}

variable "github_deploy_environment" {
  description = "The GitHub environment the deploy job runs in; only that job may impersonate the deployer."
  type        = string
  default     = "gcp-production"
}

variable "github_deploy_branch" {
  description = "The branch the deploy workflow must run from and be read from; a run from any other branch cannot impersonate the deployer."
  type        = string
  default     = "main"
  validation {
    condition     = can(regex("^[A-Za-z0-9._/-]+$", var.github_deploy_branch))
    error_message = "github_deploy_branch is a branch name, for example main."
  }
}

variable "deletion_protection" {
  description = "Protects the database, the evidence bucket's contents and the services from a destroy."
  type        = bool
  default     = true
}
