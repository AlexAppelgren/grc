# Evidence and exports: CMEK, uniform access, versioning, no public access. The app never
# overwrites a file; versioning is the second line against an overwrite or a delete by
# mistake. A noncurrent version is kept evidence_noncurrent_days and then deleted, so the
# retention purge's whole-row deletion (CLAUDE.md section 5) also removes the file for good.
# Who read and wrote which object is in the Data Access audit logs (logging.tf).

resource "google_storage_bucket" "evidence" {
  name                        = "${var.project_id}-cw-evidence"
  location                    = upper(var.region)
  storage_class               = "STANDARD"
  uniform_bucket_level_access = true
  public_access_prevention    = "enforced"
  force_destroy               = !var.deletion_protection
  labels                      = local.labels

  versioning {
    enabled = true
  }

  encryption {
    default_kms_key_name = google_kms_crypto_key.storage.id
  }

  lifecycle_rule {
    condition {
      days_since_noncurrent_time = var.evidence_noncurrent_days
    }
    action {
      type = "Delete"
    }
  }

  depends_on = [google_kms_crypto_key_iam_member.gcs_agent]
}

# Where the agents' deploy script stages their code bundles for Agent Runtime. Holds code,
# never content. Encrypted with its own key in agent_region; a bundle that a later deploy
# overwrites stays as a noncurrent version until the lifecycle rule removes it, so what an
# agent was deployed from can be read back.
resource "google_storage_bucket" "agent_staging" {
  name                        = "${var.project_id}-cw-agent-staging"
  location                    = upper(var.agent_region)
  uniform_bucket_level_access = true
  public_access_prevention    = "enforced"
  force_destroy               = true
  labels                      = local.labels

  versioning {
    enabled = true
  }

  encryption {
    default_kms_key_name = google_kms_crypto_key.agent_staging.id
  }

  lifecycle_rule {
    condition {
      age = var.agent_staging_days
    }
    action {
      type = "Delete"
    }
  }

  lifecycle_rule {
    condition {
      days_since_noncurrent_time = var.agent_staging_days
    }
    action {
      type = "Delete"
    }
  }

  depends_on = [google_kms_crypto_key_iam_member.gcs_agent_staging]
}

# What each service does with a file, and no more (Platform/Adapters, GcsStorage):
#   the API     stores an uploaded file under a new name and reads files back. It never
#               deletes or overwrites one, and Object Creator cannot do either.
#   the worker  reads a file to scan it, deletes an infected one, and writes exports.
locals {
  evidence_roles = {
    api-create = { sa = "api", role = "roles/storage.objectCreator" }
    api-read   = { sa = "api", role = "roles/storage.objectViewer" }
    worker     = { sa = "worker", role = "roles/storage.objectUser" }
  }
}

resource "google_storage_bucket_iam_member" "evidence" {
  for_each = local.evidence_roles
  bucket   = google_storage_bucket.evidence.name
  role     = each.value.role
  member   = google_service_account.run[each.value.sa].member
}

# The images: the app's own, and a pull-through cache of Docker Hub for the ClamAV image,
# so no service pulls from the internet.
resource "google_artifact_registry_repository" "app" {
  repository_id = "compliance-watch"
  location      = var.region
  format        = "DOCKER"
  description   = "Compliance Watch images, pushed by the deploy workflow."
  kms_key_name  = google_kms_crypto_key.registry.id
  labels        = local.labels
  docker_config {
    immutable_tags = true
  }
  depends_on = [google_kms_crypto_key_iam_member.registry_agent]
}

resource "google_artifact_registry_repository" "dockerhub" {
  repository_id = "dockerhub"
  location      = var.region
  format        = "DOCKER"
  mode          = "REMOTE_REPOSITORY"
  description   = "Pull-through cache of Docker Hub, for the ClamAV image."
  kms_key_name  = google_kms_crypto_key.registry.id
  labels        = local.labels
  remote_repository_config {
    docker_repository {
      public_repository = "DOCKER_HUB"
    }
  }
  depends_on = [google_kms_crypto_key_iam_member.registry_agent]
}

locals {
  registry     = "${var.region}-docker.pkg.dev/${var.project_id}/${google_artifact_registry_repository.app.repository_id}"
  clamav_image = "${var.region}-docker.pkg.dev/${var.project_id}/${google_artifact_registry_repository.dockerhub.repository_id}/${var.clamav_image}"
}
