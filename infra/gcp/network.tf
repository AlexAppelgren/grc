# One VPC, private subnets only. Nothing here has an external address; the only way to the
# internet is the egress proxy (egress.tf), and its Cloud NAT serves the proxy alone.

resource "google_compute_network" "vpc" {
  name                    = "cw-vpc"
  auto_create_subnetworks = false
  routing_mode            = "GLOBAL" # SEB's routes, learned in region, reach the agents' subnet in agent_region too
  depends_on              = [google_project_service.this]
}

# Cloud Run's Direct VPC egress. Private Google Access reaches Google APIs without the internet.
resource "google_compute_subnetwork" "run" {
  name                     = "cw-run"
  region                   = var.region
  network                  = google_compute_network.vpc.id
  ip_cidr_range            = var.run_subnet_cidr
  private_ip_google_access = true
  log_config {
    aggregation_interval = "INTERVAL_5_SEC"
    flow_sampling        = 0.5
    metadata             = "INCLUDE_ALL_METADATA"
  }
}

# The worker alone, so that the egress proxy can tell it from the API by source range: only
# the worker fetches regulator pages (egress.tf). Cloud Run's addresses are ephemeral, so a
# policy by address has to name a whole subnet (VERIFICATION.md).
resource "google_compute_subnetwork" "worker" {
  name                     = "cw-worker"
  region                   = var.region
  network                  = google_compute_network.vpc.id
  ip_cidr_range            = var.worker_subnet_cidr
  private_ip_google_access = true
  log_config {
    aggregation_interval = "INTERVAL_5_SEC"
    flow_sampling        = 0.5
    metadata             = "INCLUDE_ALL_METADATA"
  }
}

# The internal load balancer's address and the egress proxy's address.
resource "google_compute_subnetwork" "frontend" {
  name                     = "cw-frontend"
  region                   = var.region
  network                  = google_compute_network.vpc.id
  ip_cidr_range            = var.frontend_subnet_cidr
  private_ip_google_access = true
  log_config {
    aggregation_interval = "INTERVAL_5_SEC"
    flow_sampling        = 0.5
    metadata             = "INCLUDE_ALL_METADATA"
  }
}

# Envoy proxies of the internal Application Load Balancer and of Secure Web Proxy in region.
# A proxy-only subnet takes no flow logs (VERIFICATION.md), and nothing of ours has an
# address in it, so Private Google Access is left as it is (.trivyignore.yaml).
resource "google_compute_subnetwork" "proxy_only" {
  name          = "cw-proxy-only"
  region        = var.region
  network       = google_compute_network.vpc.id
  ip_cidr_range = var.proxy_only_subnet_cidr
  purpose       = "REGIONAL_MANAGED_PROXY"
  role          = "ACTIVE"
}

# The agents' Private Service Connect interfaces land here, in the agents' region. Private
# Google Access stays off: it would give the agents a path to every Google API, and they
# reach the app and nothing else (D-157). The firewall below is the first lock, this is the
# second (.trivyignore.yaml).
resource "google_compute_subnetwork" "agents" {
  name                     = "cw-agents"
  region                   = var.agent_region
  network                  = google_compute_network.vpc.id
  ip_cidr_range            = var.agent_attachment_cidr
  private_ip_google_access = false
  log_config {
    aggregation_interval = "INTERVAL_5_SEC"
    flow_sampling        = 0.5
    metadata             = "INCLUDE_ALL_METADATA"
  }
}

# Who may put an interface on the agents' subnet. ACCEPT_AUTOMATIC would accept any
# producer that names this attachment. With ACCEPT_MANUAL only a project on the accept list
# is accepted, and Agent Runtime's service agent puts its own tenant project there when an
# agent is deployed (it holds compute.networkAttachments.update for that, iam.tf). The list
# is therefore not Terraform's to keep, and Terraform names no project in it
# (VERIFICATION.md).
resource "google_compute_network_attachment" "agents" {
  name                  = "cw-agents"
  region                = var.agent_region
  connection_preference = "ACCEPT_MANUAL"
  subnetworks           = [google_compute_subnetwork.agents.self_link]
  lifecycle {
    ignore_changes = [producer_accept_lists]
  }
}

# Cloud SQL's private IP: private services access over VPC peering.
resource "google_compute_global_address" "private_services" {
  name          = "cw-private-services"
  purpose       = "VPC_PEERING"
  address_type  = "INTERNAL"
  address       = split("/", var.private_services_cidr)[0]
  prefix_length = tonumber(split("/", var.private_services_cidr)[1])
  network       = google_compute_network.vpc.id
}

resource "google_service_networking_connection" "private_services" {
  network                 = google_compute_network.vpc.id
  service                 = "servicenetworking.googleapis.com"
  reserved_peering_ranges = [google_compute_global_address.private_services.name]
}

# The agents' subnet may reach the load balancer on 443 and nothing else: no proxy, so no
# internet. A page an agent wants is fetched for it by the worker (the source gateway).
resource "google_compute_firewall" "agents_allow" {
  name               = "cw-agents-allow-app"
  network            = google_compute_network.vpc.id
  direction          = "EGRESS"
  priority           = 1000
  source_ranges      = [var.agent_attachment_cidr]
  destination_ranges = ["${google_compute_address.lb.address}/32"]
  allow {
    protocol = "tcp"
    ports    = ["443"]
  }
  log_config {
    metadata = "INCLUDE_ALL_METADATA"
  }
}

resource "google_compute_firewall" "agents_deny" {
  name               = "cw-agents-deny-all"
  network            = google_compute_network.vpc.id
  direction          = "EGRESS"
  priority           = 65000
  source_ranges      = [var.agent_attachment_cidr]
  destination_ranges = ["0.0.0.0/0"]
  deny {
    protocol = "all"
  }
  log_config {
    metadata = "INCLUDE_ALL_METADATA"
  }
}

# The app host resolves, inside this VPC and for the agents (DNS peering), to the internal
# load balancer. SEB's own DNS forwards or mirrors it for people (README.md).
resource "google_dns_managed_zone" "app" {
  name       = "cw-app"
  dns_name   = "${var.app_host}."
  visibility = "private"
  private_visibility_config {
    networks {
      network_url = google_compute_network.vpc.id
    }
  }
  depends_on = [google_project_service.this]
}

resource "google_dns_record_set" "app" {
  managed_zone = google_dns_managed_zone.app.name
  name         = "${var.app_host}."
  type         = "A"
  ttl          = 300
  rrdatas      = [google_compute_address.lb.address]
}
