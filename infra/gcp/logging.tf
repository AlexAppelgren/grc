# Audit logs: who read and changed SEB's data through Google's APIs, kept in the EU under
# SEB's key for as long as SEB says, and sent on to SEB's SIEM when SEB names a destination.
#
# Google always writes Admin Activity logs. Data Access logs (who read or wrote data, who
# read a secret, who used a key, and the database's pgAudit entries) are off until a
# project turns them on, which this does for the services that hold SEB's data.
#
# Not decided here: Google's own buckets _Required and _Default keep their copy where the
# organisation's default storage location puts them; that is a setting of SEB's
# organisation, not of this project (README.md, "Known gaps").

locals {
  # The four audit logs: Admin Activity, Data Access, System Event and Policy Denied.
  audit_log_filter = join(" OR ", [for name in ["activity", "data_access", "system_event", "policy"] : "log_id(\"cloudaudit.googleapis.com/${name}\")"])
}

resource "google_project_iam_audit_config" "data_access" {
  for_each = toset(var.audit_data_access_services)
  project  = var.project_id
  service  = each.value
  audit_log_config {
    log_type = "ADMIN_READ"
  }
  audit_log_config {
    log_type = "DATA_READ"
  }
  audit_log_config {
    log_type = "DATA_WRITE"
  }
}

# Cloud Logging encrypts a bucket through a service account of its own, which needs the key.
data "google_logging_project_cmek_settings" "this" {
  project    = var.project_id
  depends_on = [google_project_service.this]
}

resource "google_kms_crypto_key" "logs" {
  name            = "logs"
  key_ring        = google_kms_key_ring.this.id
  rotation_period = "7776000s"
  labels          = local.labels
  lifecycle {
    prevent_destroy = true
  }
}

resource "google_kms_crypto_key_iam_member" "logging_agent" {
  crypto_key_id = google_kms_crypto_key.logs.id
  role          = "roles/cloudkms.cryptoKeyEncrypterDecrypter"
  member        = "serviceAccount:${data.google_logging_project_cmek_settings.this.service_account_id}"
}

resource "google_logging_project_bucket_config" "audit" {
  project        = var.project_id
  location       = var.region
  bucket_id      = "cw-audit"
  description    = "Compliance Watch audit logs: Admin Activity, Data Access, System Event and Policy Denied."
  retention_days = var.audit_log_retention_days
  cmek_settings {
    kms_key_name = google_kms_crypto_key.logs.id
  }
  depends_on = [google_kms_crypto_key_iam_member.logging_agent]
}

# A sink to a log bucket of the same project needs no grant (VERIFICATION.md).
resource "google_logging_project_sink" "audit" {
  name                   = "cw-audit"
  description            = "Every audit log entry of the project, to the audit bucket in the EU."
  destination            = "logging.googleapis.com/projects/${var.project_id}/locations/${var.region}/buckets/${google_logging_project_bucket_config.audit.bucket_id}"
  filter                 = local.audit_log_filter
  unique_writer_identity = true
}

# SEB's SIEM gets the same entries once SEB names where to send them. SEB grants the sink's
# writer (terraform output siem_sink_writer) the right to write there.
resource "google_logging_project_sink" "siem" {
  count                  = var.siem_sink_destination == "" ? 0 : 1
  name                   = "cw-siem"
  description            = "Every audit log entry of the project, to SEB's SIEM."
  destination            = var.siem_sink_destination
  filter                 = local.audit_log_filter
  unique_writer_identity = true
}

# The calendar feed's address carries the reader's token in its query string
# (/api/v1/calendar/feed.ics?token=..., Modules/Watch/WatchModule.cs). A request log entry
# holds the whole URL, query included (VERIFICATION.md), so every feed
# token would be stored in Cloud Logging by the load balancer and again by Cloud Run. This
# exclusion drops the request log entries of that one path before they are stored. It is
# the price of the token staying out of the logs: no request log exists for the feed.
#
# A project exclusion acts on the _Default sink only. A sink SEB's organisation adds above
# the project is not covered and needs the same exclusion (README.md, "Audit logs"). The
# audit sinks above take audit logs only, which hold no request URL of the app.
resource "google_logging_project_exclusion" "calendar_feed_requests" {
  name        = "cw-calendar-feed-requests"
  description = "Request log entries of the calendar feed: its address carries the reader's token in the query string."
  filter      = "httpRequest.requestUrl:\"/api/v1/calendar/feed.ics\""
  depends_on  = [google_project_service.this]
}
