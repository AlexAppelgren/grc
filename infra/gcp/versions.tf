terraform {
  required_version = ">= 1.11.0"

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
