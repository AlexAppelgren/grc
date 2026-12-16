# The internal Application Load Balancer: the app's only front door, reachable from this VPC
# and the networks connected to it (SEB over Interconnect or VPN, the agents over their
# Private Service Connect interface). /api/* goes straight to the API, so the API sees the
# host people opened (its sign-in redirect is built from it); everything else goes to web.

resource "google_compute_address" "lb" {
  name         = "cw-app"
  region       = var.region
  subnetwork   = google_compute_subnetwork.frontend.id
  address_type = "INTERNAL"
}

resource "google_compute_region_network_endpoint_group" "run" {
  for_each              = { api = google_cloud_run_v2_service.api.name, web = google_cloud_run_v2_service.web.name }
  name                  = "cw-${each.key}"
  region                = var.region
  network_endpoint_type = "SERVERLESS"
  cloud_run {
    service = each.value
  }
}

resource "google_compute_region_backend_service" "run" {
  for_each              = google_compute_region_network_endpoint_group.run
  name                  = "cw-${each.key}"
  region                = var.region
  load_balancing_scheme = "INTERNAL_MANAGED"
  protocol              = "HTTPS"
  # Ask streams an answer for up to LLM_DEADLINE_S; the default 30 s would cut it.
  timeout_sec = 300
  backend {
    group = each.value.id
  }
  # Request logs carry the request's URL with its query string, and the status, never a
  # body. One route of the app takes a secret in the query string, the calendar feed, so its
  # entries are kept out of storage by an exclusion (logging.tf).
  log_config {
    enable      = true
    sample_rate = 1.0
  }
}

resource "google_compute_region_url_map" "app" {
  name            = "cw-app"
  region          = var.region
  default_service = google_compute_region_backend_service.run["web"].id

  host_rule {
    hosts        = [var.app_host]
    path_matcher = "app"
  }

  path_matcher {
    name            = "app"
    default_service = google_compute_region_backend_service.run["web"].id
    path_rule {
      paths   = ["/api", "/api/*"]
      service = google_compute_region_backend_service.run["api"].id
    }
  }
}

resource "google_compute_region_ssl_policy" "modern" {
  name            = "cw-tls12-modern"
  region          = var.region
  profile         = "MODERN"
  min_tls_version = "TLS_1_2"
}

resource "google_compute_region_target_https_proxy" "app" {
  name                             = "cw-app"
  region                           = var.region
  url_map                          = google_compute_region_url_map.app.id
  certificate_manager_certificates = [var.certificate_manager_certificate]
  ssl_policy                       = google_compute_region_ssl_policy.modern.id
}

resource "google_compute_forwarding_rule" "app" {
  name                  = "cw-app"
  region                = var.region
  load_balancing_scheme = "INTERNAL_MANAGED"
  ip_protocol           = "TCP"
  port_range            = "443"
  ip_address            = google_compute_address.lb.id
  network               = google_compute_network.vpc.id
  subnetwork            = google_compute_subnetwork.frontend.id
  target                = google_compute_region_target_https_proxy.app.id
  # The agents' interfaces are in agent_region, and SEB's Interconnect may land in another region.
  allow_global_access = true
  labels              = local.labels
  depends_on          = [google_compute_subnetwork.proxy_only]
}
