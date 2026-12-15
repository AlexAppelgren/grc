# Egress to the internet: one Secure Web Proxy in explicit mode, with an allowlist by host
# name. It matches the host a client asks for (CONNECT), not addresses resolved from a name,
# which regulators' CDNs change often, and it does the DNS lookup itself, so no workload
# resolves or connects to an outside address.
#
# Who may ask it for what, by source range:
#   the worker's subnet   regulator and legislation sites (the source gateway's fetcher),
#                         the public registers (the worker's register lookups and its
#                         nightly re-check), and the platform hosts
#   the API's subnet      the platform hosts (the API and the jobs)
#   the web server's      nothing: no rule names it, and the firewall does not let it reach
#   subnet                the proxy (network.tf)
#   the agents' subnet    nothing: the firewall does not let it reach the proxy (network.tf)
#
# Provisioning the proxy creates its own Cloud NAT gateway (swg-autogen-nat) that only the
# proxy may use. Nothing else in the VPC has a NAT or an external address, so a request to a
# host that is not Google's leaves through the proxy or not at all. Google's own APIs and
# services are the other way out: Private Google Access serves them direct, with no
# allowlist (network.tf; README.md, "Known gaps").

locals {
  egress_proxy_port = 8888
  egress_proxy_url  = "http://${google_compute_address.egress_proxy.address}:${local.egress_proxy_port}"

  # What the API and the worker reach on the internet: Entra ID sign-in, Google's sign-in
  # discovery for agents' tokens, the EU Gemini endpoint (Private Google Access does not
  # serve rep.googleapis.com endpoints) and ClamAV's signature mirror.
  platform_hosts = [
    "login.microsoftonline.com",
    "accounts.google.com",
    "aiplatform.${var.gemini_location}.rep.googleapis.com",
    "database.clamav.net",
  ]
}

resource "google_compute_address" "egress_proxy" {
  name         = "cw-egress-proxy"
  region       = var.region
  subnetwork   = google_compute_subnetwork.frontend.id
  address_type = "INTERNAL"
}

resource "google_network_security_url_lists" "regulators" {
  name        = "cw-regulators"
  location    = var.region
  description = "The regulator and legislation sites the worker fetches for the agents."
  values      = var.regulator_hosts
  depends_on  = [google_project_service.this]
}

resource "google_network_security_url_lists" "registers" {
  name        = "cw-registers"
  location    = var.region
  description = "The public registers the worker reads about SEB's own companies."
  values      = var.register_hosts
  depends_on  = [google_project_service.this]
}

resource "google_network_security_url_lists" "platform" {
  name        = "cw-platform"
  location    = var.region
  description = "What the API and the worker reach on the internet."
  values      = local.platform_hosts
  depends_on  = [google_project_service.this]
}

resource "google_network_security_gateway_security_policy" "egress" {
  name        = "cw-egress"
  location    = var.region
  description = "Compliance Watch egress allowlist. Anything no rule allows is refused."
  depends_on  = [google_project_service.this]
}

resource "google_network_security_gateway_security_policy_rule" "worker_to_regulators" {
  name                    = "worker-to-regulators"
  location                = var.region
  gateway_security_policy = google_network_security_gateway_security_policy.egress.name
  enabled                 = true
  priority                = 100
  basic_profile           = "ALLOW"
  session_matcher         = "inIpRange(source.ip, '${var.worker_subnet_cidr}') && inUrlList(host(), '${google_network_security_url_lists.regulators.id}')"
}

# The register lookups and the nightly re-check run in the worker only (an outbox handler
# and a scheduled job), so the API's subnet gets no such rule. This list is not the source
# gateway's: FETCH_ALLOWED_HOSTS does not hold it, so an agent cannot ask for these hosts.
resource "google_network_security_gateway_security_policy_rule" "worker_to_registers" {
  name                    = "worker-to-registers"
  location                = var.region
  gateway_security_policy = google_network_security_gateway_security_policy.egress.name
  enabled                 = true
  priority                = 150
  basic_profile           = "ALLOW"
  session_matcher         = "inIpRange(source.ip, '${var.worker_subnet_cidr}') && inUrlList(host(), '${google_network_security_url_lists.registers.id}')"
}

resource "google_network_security_gateway_security_policy_rule" "services_to_platform" {
  name                    = "services-to-platform"
  location                = var.region
  gateway_security_policy = google_network_security_gateway_security_policy.egress.name
  enabled                 = true
  priority                = 200
  basic_profile           = "ALLOW"
  session_matcher         = "inIpRange(source.ip, '${var.run_subnet_cidr}') && inUrlList(host(), '${google_network_security_url_lists.platform.id}')"
}

resource "google_network_security_gateway_security_policy_rule" "worker_to_platform" {
  name                    = "worker-to-platform"
  location                = var.region
  gateway_security_policy = google_network_security_gateway_security_policy.egress.name
  enabled                 = true
  priority                = 300
  basic_profile           = "ALLOW"
  session_matcher         = "inIpRange(source.ip, '${var.worker_subnet_cidr}') && inUrlList(host(), '${google_network_security_url_lists.platform.id}')"
}

resource "google_network_services_gateway" "egress" {
  name                                 = "cw-egress"
  location                             = var.region
  type                                 = "SECURE_WEB_GATEWAY"
  routing_mode                         = "EXPLICIT_ROUTING_MODE"
  addresses                            = [google_compute_address.egress_proxy.address]
  ports                                = [local.egress_proxy_port]
  gateway_security_policy              = google_network_security_gateway_security_policy.egress.id
  network                              = google_compute_network.vpc.id
  subnetwork                           = google_compute_subnetwork.frontend.id
  delete_swg_autogen_router_on_destroy = true
  labels                               = local.labels
  depends_on                           = [google_compute_subnetwork.proxy_only]
}
