# Egress to the internet: one Secure Web Proxy in explicit mode, with an allowlist by host
# name. Chosen over Cloud NGFW firewall rules with FQDN objects because the agents run on
# Agent Runtime and reach this VPC through a Private Service Connect interface, where Google
# documents a proxy in the VPC as the way out (VERIFICATION.md); one proxy then serves the
# agents and the Cloud Run services alike, and it matches the host a client asks for
# (CONNECT), not addresses resolved from a name, which regulators' CDNs change often.
#
# Provisioning the proxy creates its own Cloud NAT gateway (swg-autogen-nat) that only the
# proxy may use. Nothing else in the VPC has a NAT or an external address, so a request that
# does not go through the proxy does not leave.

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
  description = "The regulator and legislation sites the agents fetch."
  values      = var.regulator_hosts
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

resource "google_network_security_gateway_security_policy_rule" "agents_to_regulators" {
  name                    = "agents-to-regulators"
  location                = var.region
  gateway_security_policy = google_network_security_gateway_security_policy.egress.name
  enabled                 = true
  priority                = 100
  basic_profile           = "ALLOW"
  session_matcher         = "inIpRange(source.ip, '${var.agent_attachment_cidr}') && inUrlList(host(), '${google_network_security_url_lists.regulators.id}')"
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
  allow_global_access                  = true # the agents' interfaces are in agent_region
  delete_swg_autogen_router_on_destroy = true
  labels                               = local.labels
  depends_on                           = [google_compute_subnetwork.proxy_only]
}
