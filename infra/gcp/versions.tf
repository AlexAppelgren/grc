terraform {
  # The version CI and the pre-push script run (.github/workflows/dotnet.yml,
  # scripts/lib/scan-tools.sh). Exact, so a plan is never made by another version than the
  # one the tests ran on. Change all three together.
  required_version = "1.17.3"

  required_providers {
    google = {
      source  = "hashicorp/google"
      version = "8.12.0"
    }
    google-beta = {
      source  = "hashicorp/google-beta"
      version = "8.12.0"
    }
  }

  # State lives in a bucket SEB creates before the first apply (README.md, step 1):
  #   terraform init -backend-config="bucket=<state bucket>" -backend-config="prefix=compliance-watch/<environment>"
  backend "gcs" {}
}

provider "google" {
  project = var.project_id
  region  = var.region
}

provider "google-beta" {
  project = var.project_id
  region  = var.region
}
