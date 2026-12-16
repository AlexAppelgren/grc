# UC-17 — Report and export

| | |
|---|---|
| Primary actor | Auditor |
| Supporting actors | Entra ID |
| Goal | Take the bank's compliance position out as a report or a file |
| State | Flow Structure Understood |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when an auditor opens Reports.

1. The system shows the dashboard: open changes by urgency, overdue actions, gaps, unconfirmed AI drafts, time to triage, open changes by regime and account, and load per owner, each tile from its own read and inside the regulatory scope. [REP-01, FP-03]
2. The auditor opens the committee pack. [REP-02]
3. The auditor asks for an export of the inventory, the changes, the cases or the audit trail in a format, with a fresh Entra ID step-up. [REP-02]
4. The system stores the export as a job, writes an audit row that names the step-up, and answers with the job before the file exists. [REP-02, AUD-01]
5. The worker builds the file, records its hash and marks the job as succeeded. [REP-02]
6. The auditor reads the status of the job until it has succeeded. [REP-02]
7. The auditor downloads the file through the API, and the system writes an audit row that names the file and the person. [REP-02, AUD-01]

The use case ends when the auditor has the file.

## Alternative flows

### A1 — No fresh step-up (at step 3)

1. The system refuses the request with "step_up_required". [REP-02]
2. The auditor signs in again under the authentication context. [REP-02]

The flow rejoins at step 3.

### A2 — No permission to export (at step 3)

1. The system refuses a member without `exports.create` with 403 and names the permission. [REP-02]

The use case ends.

### A3 — A kind of export that is not built (at step 4)

1. The system answers 501 "not_built" and stores no job. [REP-02]

The use case ends.

### A4 — A Statement of Applicability (at step 3)

1. The auditor filters the inventory export by the edition of a standard and one legal entity. [REP-02, REG-08]
2. The system puts the export date in the file and, per unit, the reference, SEB's own title, the applicability, the reason, the status, the approver and the date of the decision. [REP-02, REG-08]

The flow rejoins at step 4.

### A5 — A case file (at step 3)

1. The auditor asks for the file of one case. [CAS-07]

The flow rejoins at step 4.

### A6 — The build fails (at step 5)

1. The system marks the job as failed with a reason, and a download answers "export_not_ready". [REP-02]

The use case ends.

### A7 — The file has expired (at step 7)

1. The system refuses the download with "export_expired". [REP-02]
2. The daily job deletes the expired file and keeps the job's row. [REP-02]

The use case ends.

### A8 — A full export for SEB's archive (at step 3)

1. The auditor asks for a full export of the register, the cases, the evidence, the configuration and the audit trail in open formats. [REP-04]

The flow rejoins at step 4.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-17.1 The officer's dashboard | Basic | REP-S1 | Prepared |
| UC-17.2 The committee pack and the exports run as jobs | Basic, A6, A7 | REP-S2 | Prepared |
| UC-17.3 An export needs a fresh sign-in and the permission | Basic, A1, A2, A3 | REP-S3 | Verified |
| UC-17.4 The Statement of Applicability as a dated export | Basic, A4 | REP-S6 | Prepared |
| UC-17.5 A case file leaves as a file | Basic, A5 | CAS-S11 | Verified |

UC-17.2 stays Prepared although REP-S2 passes: its tests build an export with a test-only exporter, and the service registers only the case file's exporter.
