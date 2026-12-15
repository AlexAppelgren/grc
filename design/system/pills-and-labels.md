# Pills and labels: the contract

Taken from the prototype. The build reproduces it and the agents feed it.

## Six tones

| Tone | Background token (light / dark) | Text token | Contrast light / dark | Means |
|---|---|---|---|---|
| `information` | `l3-neutral-02` | `content-neutral-01` | 16.50 / 11.69 | Neutral fact: regime, workflow status, "Guidance", "Standard", "Monitor", "Not assessed", risk, match kind |
| `notice` | `l3-notice-02` / `l3-notice-03` | `content-notice-01` | 5.67 / 5.74 | What kind of change this is, and counts: change type, "2 open changes", "6+ months", a running agent |
| `positive` | `l3-positive-02` / `l3-positive-03` | `content-positive-03` | 6.05 / 8.06 | Good on a severity scale: "Compliant", "No action", "Closed" gap, a finished run |
| `warning` | `l3-warning-02` / `l3-warning-03` | `content-warning-01` | 5.16 / 5.92 | Needs attention: "Within 3 months", "Partly compliant", "Remediating", "Waiting for approval", "Guidance, comply or explain" |
| `negative` | `l3-negative-02` / `l3-negative-03` | `content-negative-01` | 5.24 / 5.40 | Bad on a severity scale: "Act now", "Gap", an open gap, high severity |
| `brand` | `l3-brand-02` | `content-brand-02` | 5.55 / 8.87 | Identity and scope from the shared library: instrument short name, legal entity, service, client category, flags, library tags, "Lead", "Our deadline", agent version |

Token names are Green's (`--gds-sys-color-…`), with the `brand` pair
overridden in `brand.css`. Note Green's naming: `information` is the grey
one and `notice` is blue. Tenant tags use an outlined `information` pill.
Shape (foundations.md, 2026-09-19): fully rounded, 20 px tall, 8 px side
padding, the `meta` type role (13 / 18) at 500 weight, no border. A label
wider than its container wraps inside the pill and never runs past the card.
A label is one to three words: an instrument whose short name is longer
shows its compact official reference instead, `BEK 330/2016` or
`EU 2016/167` (D-133), which the API sends as `shortName`. shadcn's
current Badge is fully rounded too; buttons, toggles and the current nav row
are 6 px, the current tab in the tab bar 16 px and the floating tab bar itself
20 px, rounder but not fully rounded (`navigation.md`, Alex 2026-10-03). So the
round shape stays the pill's alone. Was 2 by 10 px at 600.

Dark theme: the four status tones take Green's `-03` background step. At
`-02`, dark `negative` measures 4.47:1 and fails AA (dark `warning` 4.57:1,
`notice` 4.61:1, too close to the line); at `-03` the lowest is 5.40:1.
Light is unchanged. `frontend/src/components/ui/pill-tones.ts` maps one
background per tone for both themes, so it needs a dark mapping to match.

There is no seventh tone and no component accepts a colour.

## Where tone comes from

| Source | Rule |
|---|---|
| Slot | Change type is `notice`. Scope facets, instrument, flags and library tags are `brand`. Regime and workflow status are `information` |
| Kind with severity | The fixed ordinal decides: urgency (act now `negative`, within 3 months `warning`, 6+ months `notice`, monitor `information`, no action `positive`), compliance category (compliant `positive`, partly `warning`, gap `negative`, not assessed `information`), gap category (open `negative`, remediating `warning`, risk accepted `information`, closed `positive`), severity (high `negative`, medium `warning`, low `information`) |
| Kind (support access grant, c8-cards-admin) | Requested reads "Waiting for approval" `warning`; approved and inside its window reads "Active" `notice`, like a running agent; ended, revoked, declined and lapsed are `information` |
| Computed | "Waiting for approval" `warning` (a request someone else decides, such as a risk acceptance; never applicability, which one person sets, D-75), "N open changes" `notice`, "Change pending: …" `warning`, "Added when approved" and "Removed when approved" `warning`, "You" `positive` |

An admin adds a value by typing a label, its translations and a usage note.
A new compliance sub-status inherits the tone of its category.

## Case work

| Source | Rule |
|---|---|
| Slot | Workflow status stays in its `information` slot and reads the tenant's sub-status label ("Waiting for legal" under `assessing`), never a tone of its own: a sub-status changes the words, not the tone (CAS-S13) |
| Kind with severity | Evidence scan state (`ScanState` plus `pending`): pending "Being checked" `notice`, clean "Checked" `positive`, error "Could not be checked" `warning`, infected "Refused, malware found" `negative` |
| Computed | An open action whose due date is before the tenant-local today reads "Overdue" `negative`; a due date not yet passed, and any completed action, shows no pill, only the date and days left as text |

Action row order: completion, title, owner, due date, "Overdue" if it applies,
then days left or days late as text in tabular numerals.

## Slot order

| Record | Order |
|---|---|
| Change row and header | Change type, urgency, flags, then workflow status (header only), then authority and date as plain meta text |
| Obligation row | Instrument, "Guidance" if not binding ("Standard" when the binding level's kind is `standard`), applicability, compliance status if it applies, "N open changes" |
| Obligation header | Instrument, regime, binding level ("Standard" when its kind is `standard`), compliance status |
| Instrument header and row | Short name, level, binding level ("Standard" when the level's kind is `standard`), jurisdiction, regime |
| Scope block | One `brand` pill per term. "All services" when every term is selected. Plain text "Not client-specific" when the list is empty, because empty means no restriction |
| Gap | Gap status, severity, source |
| Roadmap item | Urgency or "Our deadline", then date and days left as text |

## Labels

Phrases, never codes: `new` reads "Needs triage", `signoff` reads "Waiting
for sign-off", non-binding reads "Guidance, comply or explain", and a
level whose kind is `standard` reads "Standard" in `information` in both
binding slots whatever `binding` says, because an edition of a standard is
neither law nor guidance (D-37). Vocabulary
labels come from their rows in the user's language. Computed labels come
from the message catalogs with plural forms. The API sends keys, kinds and
facts, never a phrase.

## For agents

Agents read key, label and usage note at run start, submit keys only, and
their classifications show as suggestions until a person confirms. A new
term is a proposal. A re-tag request applies a new value to existing records
as one batch proposal.

## Notification kinds (chunk 10)

A notification's pill takes its tone from its kind, a fixed code list
(`notification.kind`), never from the record it points at. Drawn in
`screens/tenant-notifications.html`.

| Kind | Tone | Label |
|---|---|---|
| `mention`, `assigned`, `participant_added` | `information` | "Mention", "Assigned to you", "Added to" |
| `signoff_requested`, `approval_requested`, `due_soon`, `review_due`, `proposal_waiting` | `warning` | "Sign-off requested", "Approval requested", "Due soon", "Review due", "Proposal waiting" |
| `overdue`, `escalation` | `negative` | "Overdue", "Escalated" |
| `involved_item_changed`, `saved_search_hit` | `notice` | "Change on your item", "New search match" |

The comments panel (`comments-and-mentions.md`), the workflow settings and the
out-of-office page add no pill.

## Chunk 11: agents, definitions, batch review and jurisdictions (c11-cards-agents-security)

Each is from the record's own facts, never chosen by a person. Where a pill above already
covers a case (agent version `brand`, a finished run `positive`, a running agent `notice`,
"Added when approved" and "Removed when approved" `warning`), the chunk 11 cards reuse it.

| Pill | Tone | Slot or kind, and why |
|---|---|---|
| Agent state: "On", "Paused", "Off" | `positive`, `warning`, `information` | Kind (a bank's own agent). On is the working state; Paused needs attention because nothing runs until someone resumes it; Off is a neutral fact (`admin-agents.html`) |
| Run status: "Done", "Running", "Stopped", "Failed" | `positive`, `notice`, `warning`, `negative` | Kind (agent run), a severity scale. Done and Running are the finished run and the running agent above; Stopped was interrupted by a person; Failed did not finish (`admin-agents.html`, `console-agent-definitions.html`) |
| Jurisdiction on an agent: "EU", "Sweden", … | `brand` | Slot: a scope facet, what the agent covers or sweeps |
| Definition scope: "Platform", "For banks" | `information` | Slot: a neutral fact about who runs the definition (`console-agent-definitions.html`) |
| Definition state: "Active", "Draft" | `positive`, `information` | Kind: a published current version, or none yet |
| Version state: "Current", "Retired" | `positive`, `information` | Kind: the version new runs use, or one no run starts on again |
| Proposal kind "Re-tag" | `notice` | Slot: the proposal kind, as every kind in the queue (`console-queue-batch.html`) |
| Batch and row status: "Waiting", "Approved", "Rejected" | `warning`, `positive`, `information` | The queue's own statuses (`console-queue.html`), applied to the batch and to each row |
| Library tag in a batch's before and after | `brand` | Slot: library tags, as above |
| Jurisdiction row: the label, "Retired", "Rename waiting for review" | `brand`, `information`, `warning` | The label is a scope facet; Retired is a neutral fact; waiting for review is computed from the open proposal, like "Waiting for approval" (`admin-vocabulary.html` console variant) |

`admin-security.html` adds no pill: every state there is a sentence.

## Agent access: entries, identities and reach (acc-cards)

From the record's own facts, never chosen by a person. In the SEB edition a machine signs in as
a registered workload identity (a principal), not with a key; the same identity rows appear on
an entry and on the console's agent identities page.

| Pill | Tone | Slot or kind, and why |
|---|---|---|
| Entry state: "Active", "Revoked" | `positive`, `information` | Kind (an agent access entry). Active is the working state; Revoked is a neutral fact, since a revoked entry is kept, read-only, and never comes back (`admin-agent-access.html`) |
| What an entry reads now: "Reads our register", "Library only" | `notice`, `information` | Computed from both halves of tenant reach (ACC-08): on only when the organisation's switch and the entry's own toggle are both on. Reads our register is `notice`, a fact worth seeing because the bank's own judgement leaves the zone; Library only is the neutral default. With the organisation's switch off every entry reads Library only, whatever its own toggle says |
| Department and product on an entry | `brand` | Slot: scope facets, as the scope block above. Naming none renders plain text "All of our regulatory scope", because empty means no narrowing |
| Identity state: "Active", "Never used", "Revoked" | `positive`, `information`, `warning` | Computed from the identity's own dates. Revoked is a warning: it has stopped working for good, and the row stays so the security log has something to point at |
| Issuer: "Google", "Entra ID" | `information` | Kind, a neutral fact about who issues the identity's tokens |
| Agent on a console identity | `brand` | Slot: the agent version pill above |
| Scope on an identity: "library read", … | `information` | Slot: a neutral fact |

`admin-security.html`'s tenant reach panel adds no pill: every state there is a sentence, and a
request waiting for its second person is a warning banner naming who asked.

## The bank's own records and scope items (D-89)

Drawn on `design/screens/tenant-private-records.html` and `admin-footprint.html`
(states 21 to 29); OWN-01, OWN-03, OWN-04, INV-07. Each tone comes from a kind
the API sends, never from a person.

| Kind | Value | Label | Tone |
|---|---|---|---|
| Record owner | `tenant` | "Private to us" | `information`, outlined, the tenant-tag shape: the bank's own, never `brand`, which means the shared library |
| Record owner | `shared` | no pill | |
| Proposer, on a bank's own proposal | `agent` | "Proposed by our agent" | `brand`, the tone of an agent version |
| Proposer, on a bank's own proposal | `person` | no pill; "Proposed by {name}" or "Proposed by you" as meta text | |
| Scope item research state | `waiting_for_agent` | "Waiting for your agent" | `warning`, needs attention (the reason is meta text) |
| Scope item research state | `researching` | "Our agent is researching" | `notice`, a running agent |
| Scope item research state | `proposals_waiting` | "N proposals waiting" | `notice`, a count |
| Scope item research state | `researched` | "Researched" | `positive`, a finished run |

A bank's own proposal takes the proposal kinds and statuses the shared queue
has ("New control" is the kind of OWN-05's control, D-99). A scope item in a
pending request wears "Added when approved" or "Removed when approved" as a
term does.

| Record | Order |
|---|---|
| A bank's own obligation row and header | "Private to us", then the instrument's short name outlined, then the slots of the shared record in their order |
| A bank's own instrument header and row | "Private to us", short name outlined, then level, binding level, jurisdiction, regime |
| A bank's own proposal row and header | Kind, status, "Proposed by our agent" when the proposer is an agent |
| Scope item | Research state, then its meta line |

The "Drafted by our agent" callout on a bank's own proposal is the AI-drafted
callout (foundations.md), not a pill, and it stays until a person decides.

### Chunk 11: research requests (c11-fe-console-agents)

| Pill | Tone | Slot or kind, and why |
|---|---|---|
| Research request status: "Queued", "Running", "Done", "Failed", "Rejected", "Cancelled" | `information`, `notice`, `positive`, `negative`, `information`, `information` | Kind (`RequestState`). Queued is a neutral fact and running reads as a running agent; Done is good and Failed did not finish; Rejected and Cancelled are decisions made on purpose, never negative, like a rejected proposal (`frontend/src/features/agents/agents-presentation.ts`) |
## A member who is platform staff too (D-122)

| Pill | Tone | Slot or kind, and why |
|---|---|---|
| "Platform staff" on a member (Admin › Members, a member's page) | `notice` | Computed from the account's platform roles (`platformStaff`): a fact worth seeing, as "Reads our register" is, because the same person can work in the platform console. First in the row, before the roles |

## Feedback (SEB edition)

| Pill | Tone | Slot or kind, and why |
|---|---|---|
| Feedback status: "New", "Under review", "Planned", "Done", "Declined" (My feedback, Admin › Feedback) | `notice` while open, `information` once closed | Kind (`feedback_status`): the status kind decides the tone, never the status. Open is being worked on, as a running agent is; closed is a decision made on purpose, a neutral fact, whether done or declined. The label is the vocabulary row's |

## System health (SEB edition)

Computed from the facts the API sends, never chosen by a person. Drawn on
`design/screens/console-system-health.html`.

| Pill | Tone | Slot or kind, and why |
|---|---|---|
| The worker's queue: "4 events waiting", "Nothing waiting" | `notice`, `positive` | Computed. A count is `notice`, as "2 open changes" is; an empty queue is the good end of the scale |
| "2 given up" | `negative` | Computed: events the worker stopped trying. Nothing delivers them until someone hands them back |
| Job state: "Working", "Failing" | `positive`, `negative` | Computed from the job's own dates: failing while it has failed and not worked since. A job that recovered is working, whatever its last error was |

## The gallery covers R2 (r2-gallery-coldstart-demo)

`/dev/pills` and `pills-and-labels.html` draw every R2 record type beside the R1 sections,
each through its own presentation function and in the order above: a register entry as an
inventory row (instrument, "Guidance", applicability, compliance status, "N open changes",
and "Private to us" first on the bank's own), the three applicability answers, every case
category with one sub-status label ("Waiting for legal" stays `information`), evidence scan
states and "Overdue", a participant's "You" and a contributor team, every notification kind,
My work's repeated pills, a certificate's "Our deadline", a bank's agent, run, research
request and definition states, an agent access entry with its reach and its credentials, a
feedback status open and closed, and the bank's own records with "Proposed by our agent" and a scope
item's research states. `frontend/tests/e2e/pills.gallery.spec.ts` pins each section's
pills as text; a changed tone, label or slot order fails it.
