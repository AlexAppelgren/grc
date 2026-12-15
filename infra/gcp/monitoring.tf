# What an operator is told on day one, and nothing more: an error in the API's or the
# worker's log, an API that fails its requests, a request the egress proxy refused, a
# connection the agents' firewall denied, a database that runs out of CPU, disk or
# connections, and an app that does not answer. Who is told is a variable
# (alert_notification_channels): SEB creates the channels, because an address or a pager key
# is SEB's. Without a channel an alert still opens an incident in Cloud Monitoring. No
# dashboards.

# ---------------------------------------------------------------------------- error logs

# The backend writes one JSON line per entry with a severity (Platform/Http/
# CloudLogFormatter.cs), so Cloud Logging files it at its level. A log-based alert takes one
# condition and needs a limit on how often it notifies (VERIFICATION.md).
resource "google_monitoring_alert_policy" "error_log" {
  for_each     = toset(["api", "worker"])
  display_name = "Compliance Watch: the ${each.key} logged an error"
  combiner     = "OR"
  severity     = "ERROR"
  user_labels  = local.labels

  conditions {
    display_name = "A log entry of severity ERROR or above from the ${each.key}"
    condition_matched_log {
      filter = "resource.type=\"cloud_run_revision\" AND resource.labels.service_name=\"${each.key}\" AND severity>=ERROR"
    }
  }

  alert_strategy {
    notification_rate_limit {
      period = "${var.alert_error_log_minutes * 60}s"
    }
  }

  documentation {
    mime_type = "text/markdown"
    content   = "The ${each.key} wrote a log entry of severity ERROR or above. Read the entry in Logs Explorer: resource.type=\"cloud_run_revision\" resource.labels.service_name=\"${each.key}\" severity>=ERROR. The log names an exception's type and the request id, never content."
  }

  notification_channels = var.alert_notification_channels
  depends_on            = [google_project_service.this]
}

# ------------------------------------------------------------------- the API's failures

# The uptime check below asks the web server for a static file, so it stays green while the
# API is down. This alert reads the load balancer's own count of the requests it routed to
# the API's backend service and opens when the share answered with a 5xx status is above
# alert_api_error_ratio. The load balancer's metric is used, not Cloud Run's: Cloud Run's
# request count leaves out the requests that never reach a container instance, which are
# the ones a dead API produces (VERIFICATION.md). With no request at all there is no ratio
# and the alert stays closed: it sees a failing API, not an idle one.
locals {
  api_requests_filter = join(" AND ", [
    "resource.type=\"internal_http_lb_rule\"",
    "resource.labels.backend_target_name=\"${google_compute_region_backend_service.run["api"].name}\"",
    "metric.type=\"loadbalancing.googleapis.com/https/internal/request_count\"",
  ])
}

resource "google_monitoring_alert_policy" "api_errors" {
  display_name = "Compliance Watch: the API fails its requests"
  combiner     = "OR"
  severity     = "ERROR"
  user_labels  = local.labels

  conditions {
    display_name = "The share of the API's requests answered with a 5xx status"
    condition_threshold {
      filter             = "${local.api_requests_filter} AND metric.labels.response_code_class=500"
      denominator_filter = local.api_requests_filter
      comparison         = "COMPARISON_GT"
      threshold_value    = var.alert_api_error_ratio
      duration           = "${var.alert_window_minutes * 60}s"
      aggregations {
        alignment_period     = "60s"
        per_series_aligner   = "ALIGN_DELTA"
        cross_series_reducer = "REDUCE_SUM"
        group_by_fields      = ["resource.label.backend_target_name"]
      }
      denominator_aggregations {
        alignment_period     = "60s"
        per_series_aligner   = "ALIGN_DELTA"
        cross_series_reducer = "REDUCE_SUM"
        group_by_fields      = ["resource.label.backend_target_name"]
      }
      trigger {
        count = 1
      }
    }
  }

  documentation {
    mime_type = "text/markdown"
    content   = "For ${var.alert_window_minutes} minutes the load balancer answered more than ${var.alert_api_error_ratio * 100} percent of the requests to the API with a 5xx status. Check the API's revisions in Cloud Run (a revision that does not start serves nothing), its log, and the database: the API's startup check waits for it."
  }

  notification_channels = var.alert_notification_channels
  depends_on            = [google_project_service.this]
}

# -------------------------------------------------------------- refusals at the two locks

# Two things that should not happen in ordinary running, each written to a log by the lock
# that stopped it. The egress proxy logs every request it refuses: a site that moved to a
# host the allowlists do not name, or a process asking for a host it has no business with.
# The agents' deny rule logs every connection it denies: an agent trying to reach anything
# but the app. The filters are Google's own (VERIFICATION.md). A log-based alert takes one
# condition and needs a limit on how often it notifies, as above.
locals {
  refusal_alerts = {
    egress-proxy = {
      title  = "the egress proxy refused a request"
      filter = "logName=\"projects/${var.project_id}/logs/networkservices.googleapis.com%2Fgateway_requests\" AND resource.type=\"networkservices.googleapis.com/Gateway\" AND jsonPayload.enforcedGatewaySecurityPolicy.matchedRules.action=\"DENIED\""
      advice = "The entry names the host that was asked for and the address that asked. A regulator's or a register's site that moved needs its new host in regulator_hosts or register_hosts. A host nobody expects means a process tried to reach it: find out which and why."
    }
    agents-firewall = {
      title  = "the agents' firewall denied a connection"
      filter = "logName=\"projects/${var.project_id}/logs/compute.googleapis.com%2Ffirewall\" AND resource.type=\"gce_subnetwork\" AND jsonPayload.rule_details.reference=\"network:${google_compute_network.vpc.name}/firewall:${google_compute_firewall.agents_deny.name}\" AND jsonPayload.disposition=\"DENIED\""
      advice = "An agent tried to reach something other than the app through its interface in this VPC. The entry names the destination. An agent reaches the app and nothing else (D-157): read the agent's run and what it was given to read."
    }
  }
}

resource "google_monitoring_alert_policy" "refusal" {
  for_each     = local.refusal_alerts
  display_name = "Compliance Watch: ${each.value.title}"
  combiner     = "OR"
  severity     = "WARNING"
  user_labels  = local.labels

  conditions {
    display_name = each.value.title
    condition_matched_log {
      filter = each.value.filter
    }
  }

  alert_strategy {
    notification_rate_limit {
      period = "${var.alert_error_log_minutes * 60}s"
    }
  }

  documentation {
    mime_type = "text/markdown"
    content   = "Compliance Watch: ${each.value.title}. ${each.value.advice}"
  }

  notification_channels = var.alert_notification_channels
  depends_on            = [google_project_service.this]
}

# ------------------------------------------------------------------------------ database

locals {
  # One project holds one environment and one instance, so the resource type alone names it.
  sql_alerts = {
    cpu = {
      title     = "the database's CPU is above ${var.alert_sql_cpu_utilization * 100} percent"
      metric    = "cloudsql.googleapis.com/database/cpu/utilization"
      threshold = var.alert_sql_cpu_utilization
      reducer   = "REDUCE_MEAN"
      advice    = "Look at Query Insights for the statements that use it; raise sql_tier if the load is real."
    }
    disk = {
      title     = "the database's disk is above ${var.alert_sql_disk_utilization * 100} percent"
      metric    = "cloudsql.googleapis.com/database/disk/utilization"
      threshold = var.alert_sql_disk_utilization
      reducer   = "REDUCE_MEAN"
      advice    = "The disk grows by itself, so this means it grows fast. The audit log is written to this disk before it reaches Cloud Logging; check what fills it."
    }
    connections = {
      title     = "the database has more than ${var.alert_sql_connections} connections"
      metric    = "cloudsql.googleapis.com/database/postgresql/num_backends"
      threshold = var.alert_sql_connections
      reducer   = "REDUCE_SUM" # the metric is per database; the limit is per instance
      advice    = "The instance refuses new connections at max_connections. Check how many instances of the API and the worker run and how large their pools are."
    }
  }
}

resource "google_monitoring_alert_policy" "sql" {
  for_each     = local.sql_alerts
  display_name = "Compliance Watch: ${each.value.title}"
  combiner     = "OR"
  severity     = "WARNING"
  user_labels  = local.labels

  conditions {
    display_name = each.value.title
    condition_threshold {
      filter          = "resource.type=\"cloudsql_database\" AND metric.type=\"${each.value.metric}\""
      comparison      = "COMPARISON_GT"
      threshold_value = each.value.threshold
      duration        = "${var.alert_window_minutes * 60}s"
      aggregations {
        alignment_period     = "60s"
        per_series_aligner   = "ALIGN_MEAN"
        cross_series_reducer = each.value.reducer
        group_by_fields      = ["resource.label.database_id"]
      }
      trigger {
        count = 1
      }
    }
  }

  documentation {
    mime_type = "text/markdown"
    content   = "For ${var.alert_window_minutes} minutes ${each.value.title}. ${each.value.advice}"
  }

  notification_channels = var.alert_notification_channels
  depends_on            = [google_project_service.this]
}

# -------------------------------------------------------------------------------- uptime

# The load balancer has no public address, so a public uptime check cannot reach it. A
# private uptime check can: Service Directory holds the load balancer's internal address,
# and Google's checkers reach it from 35.199.192.0/19 (VERIFICATION.md). The check asks the
# web server for a static file through the load balancer, so it proves the load balancer,
# its certificate being served and the web service. It sends no Host header of ours (a
# private check must not), so the URL map's default, the web service, answers it. A private
# check never validates the certificate.
#
# The first private check of a project makes Cloud Monitoring create a service account and
# give it two Service Directory roles. Where SEB's organisation forbids that grant, creating
# the check fails once; README.md, "Alerts", has the two commands.
resource "google_service_directory_namespace" "uptime" {
  namespace_id = "cw-uptime"
  location     = var.region
  labels       = local.labels
  depends_on   = [google_project_service.this]
}

resource "google_service_directory_service" "app" {
  service_id = "cw-app"
  namespace  = google_service_directory_namespace.uptime.id
}

resource "google_service_directory_endpoint" "app" {
  endpoint_id = "load-balancer"
  service     = google_service_directory_service.app.id
  address     = google_compute_address.lb.address
  port        = 443
  network     = "projects/${data.google_project.this.number}/locations/global/networks/${google_compute_network.vpc.name}"
}

# Google's private uptime checkers, to the load balancer on 443 and nothing else.
resource "google_compute_firewall" "uptime_checkers" {
  name               = "cw-allow-uptime-checkers"
  network            = google_compute_network.vpc.id
  direction          = "INGRESS"
  priority           = 1000
  source_ranges      = ["35.199.192.0/19"]
  destination_ranges = ["${google_compute_address.lb.address}/32"]
  allow {
    protocol = "tcp"
    ports    = ["443"]
  }
  log_config {
    metadata = "INCLUDE_ALL_METADATA"
  }
}

resource "google_monitoring_uptime_check_config" "app" {
  display_name = "Compliance Watch: the app answers"
  timeout      = "10s"
  period       = "${var.uptime_check_period_seconds}s"
  checker_type = "VPC_CHECKERS"
  user_labels  = local.labels

  http_check {
    path           = "/robots.txt"
    port           = 443
    use_ssl        = true
    request_method = "GET"
    accepted_response_status_codes {
      status_class = "STATUS_CLASS_2XX"
    }
  }

  monitored_resource {
    type = "servicedirectory_service"
    labels = {
      project_id     = var.project_id
      location       = var.region
      namespace_name = google_service_directory_namespace.uptime.namespace_id
      service_name   = google_service_directory_service.app.service_id
    }
  }

  depends_on = [google_service_directory_endpoint.app, google_compute_firewall.uptime_checkers]
}

resource "google_monitoring_alert_policy" "uptime" {
  display_name = "Compliance Watch: the app does not answer"
  combiner     = "OR"
  severity     = "CRITICAL"
  user_labels  = local.labels

  conditions {
    display_name = "The uptime check fails from more than one location"
    condition_threshold {
      filter          = "metric.type=\"monitoring.googleapis.com/uptime_check/check_passed\" AND metric.label.check_id=\"${google_monitoring_uptime_check_config.app.uptime_check_id}\" AND resource.type=\"servicedirectory_service\""
      comparison      = "COMPARISON_GT"
      threshold_value = 1
      duration        = "${var.alert_window_minutes * 60}s"
      aggregations {
        alignment_period     = "1200s"
        per_series_aligner   = "ALIGN_NEXT_OLDER"
        cross_series_reducer = "REDUCE_COUNT_FALSE"
        group_by_fields      = ["resource.label.*"]
      }
      trigger {
        count = 1
      }
    }
  }

  documentation {
    mime_type = "text/markdown"
    content   = "The load balancer did not answer /robots.txt with a 2xx for ${var.alert_window_minutes} minutes. Check the load balancer, the web service's revisions in Cloud Run and the certificate in Certificate Manager."
  }

  notification_channels = var.alert_notification_channels
}
