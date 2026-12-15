# Customer-managed keys: one per purpose, so revoking one stops one thing. Rotated every 90
# days; the old versions stay to decrypt what they encrypted. A key is chosen when a
# repository or a secret is created and cannot be added afterwards (VERIFICATION.md): on an
# environment that already runs, Terraform replaces the repositories and the secrets.

resource "google_kms_key_ring" "this" {
  name       = "cw-${var.environment}"
  location   = var.region
  depends_on = [google_project_service.this]
}

resource "google_kms_crypto_key" "sql" {
  name            = "cloud-sql"
  key_ring        = google_kms_key_ring.this.id
  rotation_period = "7776000s"
  labels          = local.labels
  lifecycle {
    prevent_destroy = true
  }
}

resource "google_kms_crypto_key" "storage" {
  name            = "storage"
  key_ring        = google_kms_key_ring.this.id
  rotation_period = "7776000s"
  labels          = local.labels
  lifecycle {
    prevent_destroy = true
  }
}

# Encrypts the ASP.NET Core data protection keys before they are stored in the database
# (DATA_PROTECTION_KMS_KEY): a database reader cannot decrypt a session ticket.
resource "google_kms_crypto_key" "data_protection" {
  name            = "data-protection"
  key_ring        = google_kms_key_ring.this.id
  rotation_period = "7776000s"
  labels          = local.labels
  lifecycle {
    prevent_destroy = true
  }
}

# The images in Artifact Registry, and the secrets in Secret Manager.
resource "google_kms_crypto_key" "registry" {
  name            = "registry"
  key_ring        = google_kms_key_ring.this.id
  rotation_period = "7776000s"
  labels          = local.labels
  lifecycle {
    prevent_destroy = true
  }
}

resource "google_kms_crypto_key" "secrets" {
  name            = "secrets"
  key_ring        = google_kms_key_ring.this.id
  rotation_period = "7776000s"
  labels          = local.labels
  lifecycle {
    prevent_destroy = true
  }
}

# A key has to sit where the data it encrypts sits (VERIFICATION.md). The agents' staging
# bucket is in agent_region, so its key has a ring of its own there.
resource "google_kms_key_ring" "agents" {
  name       = "cw-${var.environment}-agents"
  location   = var.agent_region
  depends_on = [google_project_service.this]
}

resource "google_kms_crypto_key" "agent_staging" {
  name            = "agent-staging"
  key_ring        = google_kms_key_ring.agents.id
  rotation_period = "7776000s"
  labels          = local.labels
  lifecycle {
    prevent_destroy = true
  }
}

# The Google service agents that encrypt on our behalf.
resource "google_project_service_identity" "sql" {
  provider = google-beta
  service  = "sqladmin.googleapis.com"
}

resource "google_project_service_identity" "registry" {
  provider = google-beta
  service  = "artifactregistry.googleapis.com"
}

resource "google_project_service_identity" "secrets" {
  provider = google-beta
  service  = "secretmanager.googleapis.com"
}

data "google_storage_project_service_account" "gcs" {
  depends_on = [google_project_service.this]
}

resource "google_kms_crypto_key_iam_member" "sql_agent" {
  crypto_key_id = google_kms_crypto_key.sql.id
  role          = "roles/cloudkms.cryptoKeyEncrypterDecrypter"
  member        = google_project_service_identity.sql.member
}

resource "google_kms_crypto_key_iam_member" "gcs_agent" {
  crypto_key_id = google_kms_crypto_key.storage.id
  role          = "roles/cloudkms.cryptoKeyEncrypterDecrypter"
  member        = data.google_storage_project_service_account.gcs.member
}

resource "google_kms_crypto_key_iam_member" "gcs_agent_staging" {
  crypto_key_id = google_kms_crypto_key.agent_staging.id
  role          = "roles/cloudkms.cryptoKeyEncrypterDecrypter"
  member        = data.google_storage_project_service_account.gcs.member
}

resource "google_kms_crypto_key_iam_member" "registry_agent" {
  crypto_key_id = google_kms_crypto_key.registry.id
  role          = "roles/cloudkms.cryptoKeyEncrypterDecrypter"
  member        = google_project_service_identity.registry.member
}

resource "google_kms_crypto_key_iam_member" "secrets_agent" {
  crypto_key_id = google_kms_crypto_key.secrets.id
  role          = "roles/cloudkms.cryptoKeyEncrypterDecrypter"
  member        = google_project_service_identity.secrets.member
}

resource "google_kms_crypto_key_iam_member" "data_protection_api" {
  crypto_key_id = google_kms_crypto_key.data_protection.id
  role          = "roles/cloudkms.cryptoKeyEncrypterDecrypter"
  member        = google_service_account.run["api"].member
}
