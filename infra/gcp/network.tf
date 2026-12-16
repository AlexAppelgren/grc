# One VPC, private subnets only. Nothing here has an external address. The only way to a
# host that is not Google's is the egress proxy (egress.tf), and its Cloud NAT serves the
# proxy alone. Google's own APIs and services are reached direct, through Private Google
# Access, without the proxy's allowlist (see the firewall rules below).

resource "google_compute_network" "vpc" {
  name                    = "cw-vpc"
  auto_create_subnetworks = false
  routing_mode            = "GLOBAL" # SEB's routes, learned in region, reach the agents' subnet in agent_region too
  depends_on              = [google_project_service.this]
}

# Cloud Run's Direct VPC egress for the API and the jobs. Private Google Access reaches
# Google's APIs and services without an external address.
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

# The web server alone. It calls the API on the API's run.app address, which Private Google
# Access serves (VERIFICATION.md), and nothing else. Its range is among the sources of the
# deny rule below, in no allow rule and in no rule of the egress proxy, so a web server
# that was taken over reaches neither the database nor the proxy.
resource "google_compute_subnetwork" "web" {
  name                     = "cw-web"
  region                   = var.region
  network                  = google_compute_network.vpc.id
  ip_cidr_range            = var.web_subnet_cidr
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

# The API's subnet (the API and the jobs) and the worker's subnet reach three things on
# private addresses and nothing else there: the egress proxy, the database and, for the
# worker, SEB's mail relay. The web server's subnet reaches none of them: it is a source of
# the deny rule only. Without these rules the implied "allow egress" rule let a process that
# was taken over reach every private address SEB routes to this VPC.
#
# The deny names private ranges and not 0.0.0.0/0, because Private Google Access reaches
# Google's APIs on Google's public addresses, and no other public address is reachable:
# the VPC has no NAT but the proxy's own.
#
# What that leaves open, and no rule here closes: Private Google Access with the default
# domains serves most Google APIs and services, whether the app uses them or not, and
# Google's web applications (VERIFICATION.md). A process that was taken over can therefore
# send data to a bucket, a run.app service or another Google service in a project that is
# not SEB's, without the proxy and without any role in SEB's project. Only a VPC Service
# Controls perimeter closes that (README.md, "Known gaps").
#
# No log_config: firewall rule logging does not work for Cloud Run's Direct VPC egress
# (VERIFICATION.md). The subnets' flow logs record the traffic.
locals {
  # The subnets that reach the database and the egress proxy: the API's and the worker's.
  cloud_run_ranges = [var.run_subnet_cidr, var.worker_subnet_cidr]
  private_ranges   = concat(["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16"], var.private_ranges_extra)
}

resource "google_compute_firewall" "run_allow_proxy" {
  name               = "cw-run-allow-egress-proxy"
  network            = google_compute_network.vpc.id
  direction          = "EGRESS"
  priority           = 1000
  source_ranges      = local.cloud_run_ranges
  destination_ranges = ["${google_compute_address.egress_proxy.address}/32"]
  allow {
    protocol = "tcp"
    ports    = [tostring(local.egress_proxy_port)]
  }
}

resource "google_compute_firewall" "run_allow_database" {
  name               = "cw-run-allow-database"
  network            = google_compute_network.vpc.id
  direction          = "EGRESS"
  priority           = 1000
  source_ranges      = local.cloud_run_ranges
  destination_ranges = [var.private_services_cidr]
  allow {
    protocol = "tcp"
    ports    = ["5432"]
  }
}

# Only the worker sends mail (its outbox handlers and its scheduled jobs).
resource "google_compute_firewall" "worker_allow_smtp" {
  count              = length(var.smtp_relay_cidrs) > 0 ? 1 : 0
  name               = "cw-worker-allow-smtp"
  network            = google_compute_network.vpc.id
  direction          = "EGRESS"
  priority           = 1000
  source_ranges      = [var.worker_subnet_cidr]
  destination_ranges = var.smtp_relay_cidrs
  allow {
    protocol = "tcp"
    ports    = [tostring(var.smtp_port)]
  }
}

resource "google_compute_firewall" "run_deny_private" {
  name               = "cw-run-deny-private"
  network            = google_compute_network.vpc.id
  direction          = "EGRESS"
  priority           = 65000
  source_ranges      = concat(local.cloud_run_ranges, [var.web_subnet_cidr])
  destination_ranges = local.private_ranges
  deny {
    protocol = "all"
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
