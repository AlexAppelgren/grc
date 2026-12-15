# Cloud SQL for PostgreSQL 16: private IP only, IAM database authentication, CMEK, daily
# backups with point-in-time recovery. The extensions (vector, citext, pg_trgm, pgaudit) and
# the roles are created once by hand (db/roles.sql, README.md step 4); the migrations then
# find them in place.

# The instance's server CA certificates (the current one, and the next one while a rotation is
# under way), so the API, the worker and migrate verify the server they connect to.
data "google_sql_ca_certs" "db" {
  instance = google_sql_database_instance.db.name
}

resource "google_sql_database_instance" "db" {
  name                = "cw-${var.environment}"
  region              = var.region
  database_version    = "POSTGRES_16"
  encryption_key_name = google_kms_crypto_key.sql.id
  deletion_protection = var.deletion_protection

  settings {
    edition                     = "ENTERPRISE"
    tier                        = var.sql_tier
    availability_type           = var.sql_availability_type
    disk_type                   = "PD_SSD"
    disk_autoresize             = true
    deletion_protection_enabled = var.deletion_protection
    user_labels                 = local.labels

    ip_configuration {
      ipv4_enabled    = false
      private_network = google_compute_network.vpc.id
      ssl_mode        = "ENCRYPTED_ONLY"
    }

    backup_configuration {
      enabled                        = true
      point_in_time_recovery_enabled = true
      transaction_log_retention_days = 7
      start_time                     = "01:00"
      location                       = var.region
      backup_retention_settings {
        retained_backups = 30
        retention_unit   = "COUNT"
      }
    }

    maintenance_window {
      day          = 7 # Sunday
      hour         = 2
      update_track = "stable"
    }

    database_flags {
      name  = "cloudsql.iam_authentication"
      value = "on"
    }

    # What the database writes to its log: who connects and leaves, a wait for a lock, a
    # checkpoint and a temporary file. None of these carries a statement.
    database_flags {
      name  = "log_connections"
      value = "on"
    }
    database_flags {
      name  = "log_disconnections"
      value = "on"
    }
    database_flags {
      name  = "log_checkpoints"
      value = "on"
    }
    database_flags {
      name  = "log_lock_waits"
      value = "on"
    }
    database_flags {
      name  = "log_temp_files"
      value = "0"
    }

    # pgAudit records the statements of the classes in sql_pgaudit_log (by default changes
    # to roles, grants and the schema) as Data Access audit logs (logging.tf). It needs the
    # extension too, which db/roles.sql creates. Turning cloudsql.enable_pgaudit on or off
    # restarts the instance (VERIFICATION.md).
    database_flags {
      name  = "cloudsql.enable_pgaudit"
      value = "on"
    }
    database_flags {
      name  = "pgaudit.log"
      value = var.sql_pgaudit_log
    }

    # No query text in Query Insights: a query's parameters can hold content.
    insights_config {
      query_insights_enabled  = true
      record_application_tags = false
      record_client_address   = false
      query_string_length     = 256
    }
  }

  depends_on = [
    google_service_networking_connection.private_services,
    google_kms_crypto_key_iam_member.sql_agent,
  ]
}

resource "google_sql_database" "app" {
  name     = "compliance_watch"
  instance = google_sql_database_instance.db.name
}

# The API's and the worker's database users are their service accounts (IAM database
# authentication): no password exists. Each is a member of cw_app (db/roles.sql), the role
# the migrations grant table privileges to; neither owns anything.
resource "google_sql_user" "iam" {
  for_each = toset(["api", "worker"])
  name     = local.db_user[each.key]
  instance = google_sql_database_instance.db.name
  type     = "CLOUD_IAM_SERVICE_ACCOUNT"
}

locals {
  # Cloud SQL names a service account's database user by its email without .gserviceaccount.com.
  db_user = { for k in ["api", "worker"] : k => trimsuffix(google_service_account.run[k].email, ".gserviceaccount.com") }
  db_host = google_sql_database_instance.db.private_ip_address
  # The password is a short-lived Google token the app fetches itself (DB_IAM_AUTH).
  database_url = { for k, user in local.db_user : k => "postgres://${urlencode(user)}@${local.db_host}:5432/${google_sql_database.app.name}" }
}

# The migrator is the built-in role cw_migrator, created by db/roles.sql with a password: the
# schema's triggers recognise the migrator by its login name (session_user = 'cw_migrator'),
# which an IAM user cannot have (README.md, "Why the migrator has a password"). Its connection
# string lives here, added by the person who creates the role; only the migrate job reads it.
resource "google_secret_manager_secret" "migrator_database_url" {
  secret_id = "cw-migrator-database-url"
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
