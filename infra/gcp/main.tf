# Compliance Watch, SEB edition, on GCP (one root module; README.md explains the order of
# a first apply and what a person does by hand).
#
#   people (SEB network) --Interconnect/VPN--> internal ALB (app_host, TLS)
#        /api/*  -> Cloud Run "api"   (ingress internal, Direct VPC egress)
#        /*      -> Cloud Run "web"   (ingress internal, Direct VPC egress)
#   Cloud Run "worker" (min 1, always-on CPU, ClamAV sidecar)  Cloud Run jobs "migrate", "file-library-baseline", "reindex-library"
#   Cloud SQL PostgreSQL 16 (private IP, IAM auth, CMEK, PITR)  GCS evidence (CMEK)
#   Agents on Agent Runtime (agent_region) --PSC interface--> this VPC:
#        the API through the internal ALB and nothing else: no proxy, no internet (D-157)
#   Internet egress: Secure Web Proxy, for the worker (regulator sites, registers) and the API

data "google_project" "this" {}

locals {
  labels = {
    app         = "compliance-watch"
    environment = var.environment
  }

  services = [
    "aiplatform.googleapis.com",
    "artifactregistry.googleapis.com",
    "certificatemanager.googleapis.com",
    "cloudkms.googleapis.com",
    "clouderrorreporting.googleapis.com",
    "compute.googleapis.com",
    "dns.googleapis.com",
    "iam.googleapis.com",
    "iamcredentials.googleapis.com",
    "logging.googleapis.com",
    "monitoring.googleapis.com",
    "networksecurity.googleapis.com",
    "networkservices.googleapis.com",
    "run.googleapis.com",
    "secretmanager.googleapis.com",
    "servicedirectory.googleapis.com",
    "servicenetworking.googleapis.com",
    "sqladmin.googleapis.com",
    "storage.googleapis.com",
    "sts.googleapis.com",
  ]

  app_url = "https://${var.app_host}"
}

resource "google_project_service" "this" {
  for_each           = toset(local.services)
  service            = each.value
  disable_on_destroy = false
}
