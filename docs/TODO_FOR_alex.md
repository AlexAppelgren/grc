# Things that need Alex, not an agent

Ordered by what blocks testing first. Nothing here is blocked on code.

## SEB edition (branch `claude/magical-goodall-g2kekl`, 2026-12-15)

The sections below this one are for the multi-bank product on Railway. For the SEB edition
`ANTHROPIC_API_KEY` and Railway do not apply: the model is Gemini on Vertex AI and the app
runs in SEB's Google Cloud project. What needs you or SEB is grouped below, most urgent
first in each group. Each item says what the code does today, so no answer means that
default stays. The review that raised most of them is
`docs/reviews/SEB_EDITION_REVIEW_2026-12-15.md`.

### Before the first deploy

- [ ] **Answer SEB's twenty-four open points, O-01 to O-24 (`docs/seb/SPEC.md` section 13).**
      Each has a default that the code and Terraform already use. The ones that block a
      first deploy are O-01 (project, region, how SEB's network reaches the load balancer),
      O-02 (the Entra ID tenant and app registration), O-03 (which Gemini model SEB approves
      on the EU endpoint; production refuses to start without `GEMINI_MODEL`), O-13 (host
      name and certificate) and O-14 (the SMTP relay).
- [ ] **Measure the forwarded header on the first deploy (O-22).** Log the peer address and
      `X-Forwarded-For` once behind SEB's load balancer, then set
      `FORWARDED_TRUSTED_NETWORKS` in Terraform. Today it is unset, the API believes one hop
      from any peer, and the security log most probably records the load balancer's address
      as the client's.
- [ ] **Give the mail relay's address ranges (`smtp_relay_cidrs`, O-14).** The variable is
      empty, and the firewall then lets no mail leave the worker. The worker also refuses
      to start in production without `SMTP_HOST` and `MAIL_FROM`.
- [ ] **Accept that mail goes only over STARTTLS, or ask for an override.** Every deployed
      environment requires STARTTLS at the relay, because the image runs as production.
      There is no setting to switch it off.
- [ ] **Deploy the image and the Terraform together the first time.** The liveness probes
      ask for `/live/`, which only the new image answers; Terraform applied before that
      image makes Cloud Run restart the API and the worker.
- [ ] **Start with a new Artifact Registry repository.** A customer key cannot be added to
      a repository that exists, so the Terraform assumes a new project.
- [ ] **Run the workflow "SEB edition" by hand for a commit that has no run.** The deploy
      refuses a commit without a successful run, and a commit that touched none of the
      edition's paths has none.
- [ ] **Name the reviewers of the GitHub environment `gcp-production` (O-08, O-15).** The
      deploy starts by hand and waits for nobody today.
- [ ] **Give the privacy and security contact addresses.** The build takes
      `NEXT_PUBLIC_PRIVACY_CONTACT` and `NEXT_PUBLIC_SECURITY_CONTACT`; unset, the sign-in
      screen shows no address. The vendor's `security.txt` is removed: say whether one with
      SEB's own address comes back.
- [ ] **A trial deploy.** You asked for a run on Railway meanwhile. It needs two answers
      first: how people sign in there (your own Entra ID app registration, or the stand-in
      provider of the journeys, which is not safe on a public address), and where (a new
      Railway project, or a new environment of the `bleqq` project).
- [x] **Two merge notes of the infrastructure fixes are closed.** The coverage step of the
      workflow has its script (`backend-dotnet/scripts/requirements_coverage_seb.py`), and
      the made-up application id in `PlatformTests.cs` that the secret scan flagged is
      accepted in `.gitleaks.toml` with its reason.

### Access and identity

- [ ] **Bring back a member who was removed.** Removal deactivates the membership, and
      every later sign-in answers `no_access` whatever Entra ID says; no route makes the
      member active again (Django did it with a new invitation, which this edition
      removed). Choose: a route `POST /tenant/members/{id}/reactivate` under
      `members.manage` with a step-up, or a rule that a sign-in with a valid app role
      makes the member active again. Today only someone with SQL can repair it.
- [ ] **People before their first sign-in.** A person exists in the app only after
      signing in once, so on day one the owner pickers miss colleagues Entra ID already
      gives a role, and a sign-off request reaches only approvers who have signed in. The
      screens now say so. Choose: ask everyone to sign in once at rollout, or provision
      people from Microsoft Graph.
- [ ] **Confirm one session for both kinds of role.** A person who holds an organisation
      role and a library team role has the permissions of both in one session, with no
      switch. ADR 0072 now says it amends ADR 0067 and D-122 for this edition; you have not
      said so in words.
- [ ] **Confirm the reading rule for the PRD's words.** "bleqq", "the platform", "platform
      staff", "the console" and "outside the bank" read as SEB's library team and its
      screens (`docs/seb/SPEC.md`, top).
- [ ] **May SEB's library team read the organisation's private records and proposals
      (INV-07, OWN-03, OWN-04, PRO-03)?** Today a person with only a library team role gets
      404 for a private proposal and 403 for the private queue.
- [ ] **Who reads a problem report (AUD-03)?** Today the reporter reads their own, and
      everyone who holds `proposals.create` reads and closes all of them. Nobody is told
      when one is filed.
- [ ] **Who registers the principal of a library team agent?** Today it takes both
      `agents.manage` and `agent_definitions.manage`, so `platform_admin` alone is not
      enough. Django asked for `agent_definitions.manage` only.
- [ ] **Name a second reviewer for the library agents' proposals.** A person never decides
      what a principal they registered filed, so whoever registers the library agents'
      principals cannot review their proposals.
- [ ] **Decide how fast a person removed in Entra ID must lose an open session (O-05).**
      Today the next sign-in or step-up that names no role ends every session; an untouched
      session keeps its stored roles until the idle limit (30 minutes) or the absolute
      limit (10 hours, 24 at most). At once needs a Graph lookup or an event from Entra ID.
- [ ] **Decide what happens when Entra ID takes the role from the last administrator
      (ID-09).** A change in the app that leaves no administrator is refused; a sign-in
      that does the same is not, and the organisation then has no administrator until
      Entra ID gives the role to someone.
- [ ] **Decide how a person whose Entra ID account was made again gets back in.** A new
      object id with an address that an old row holds is refused, and no screen frees the
      address.
- [ ] **Confirm the session limits (ID-08).** An administrator sets the organisation's own
      idle limit (15 to 480 minutes) and absolute limit (up to 24 hours); unset, the
      settings apply (30 minutes, 10 hours). The spec said "as settings" only.
- [ ] **Confirm what a person's own token may do.** It reads only, never steps up, counts a
      role only while the token names it, and is refused when the token names no role of
      the app. If SEB registers the API as a second app with other roles, tool tokens are
      refused; the one registration of `infra/gcp/ENTRA.md` works.
- [ ] **Confirm the accepted audiences of an Entra ID token.** The API accepts
      `ENTRA_API_AUDIENCE` and, for `api://<id>`, the id inside it. The sign-in client's
      id alone is no longer an audience.
- [ ] **Confirm that nobody changes the permissions of a role they hold.** The finding
      asked only that nobody changes their own roles; the fix refuses both (422
      `own_roles`).
- [ ] **Confirm the limit on a JSON body.** `REQUEST_BODY_MAX_BYTES` is 2 MiB, between
      64 KiB and 30 MB; file uploads keep their own limits.
- [ ] **Should the security log name a token from another Entra ID tenant, and a
      sign-out (ID-11)?** Today neither leaves a row there.
- [ ] **Confirm the "SEB edition" column for seven requirements.** ID-07 and ID-13 read
      `removed`; ID-02, ID-03, ID-10 and ID-12 read `changed`; ACC-08 reads
      `changed (SPEC 2)` while the spec's section 11 says it stays.

### Agents

- [ ] **What a research run gives back.** "Research a topic", "Check a web address" and
      "Run now" file nothing and report only counts (D-149), and the screen now says so.
      The column `research_request.result_summary` exists and is never filled. Choose
      whether the run's summary is stored and shown to the person who asked.
- [ ] **Release the agents.** The newest definitions are watch-sweeper v4,
      library-confirmer v6 and scope-researcher v4, and all three are drafts, so no agent
      runs on a schedule and `deploy.py` deploys none without `--allow-draft`. The six
      steps are in `agents-adk/README.md`, "Releasing an agent": record the evaluation
      against the approved Gemini model (no classifier calls Gemini yet, and
      library-confirmer has no labelled case), add a version folder that says
      `status: active`, publish every version up to it in order, deploy it, put its
      resource name in `agent_runtime_resources`, and register its principal. This needs a
      real model endpoint, which this branch never had.
- [ ] **Decide whether the reference data should start at the new versions.** The seed
      publishes watch-sweeper 1, library-confirmer 2 and scope-researcher 3, whose rows
      name another provider's model, and the app publishes in order only. Until an
      administrator publishes up to v4, v6 and v4, a deployed agent refuses every run, and
      each draft on the way switches the agent off.
- [ ] **May scope-researcher's account hold `agent-runs:write`?** It needs the scope to log
      its model calls, and without it the first model call stops the run. With it the
      account could also close its own run, which no tool of the agent does.
- [ ] **Approve the Gemini model and its price (O-03).** The definitions and both Terraform
      variables say `gemini-2.5-pro` as a placeholder. The agent works out cost from 400
      and 2,000 euro cents per million tokens. `gemini_model` (what the app records) and
      `agent_model` (what the agent calls) are two variables that must be kept the same.
- [ ] **Confirm that a model call the app cannot log fails the run.** The agent tries three
      times and then closes the run as failed, so that no spend hides from the cap. A retry
      can log one call twice, because the route takes no idempotency key.
- [ ] **Confirm that an agent refuses every run whose version is not its own.** It fails
      closed: publish and deploy together, or every run of that agent fails in between.
- [ ] **Should the app, and not only the agent, refuse an approval that cites a flagged
      page?** Today the agent's runner refuses it (`risk_flagged`) and names the flags with
      what it files. The app does not derive a proposal's flags from the fetched pages,
      and a person's approve-all skips only flagged proposals.
- [ ] **Set the longest time a run may take.** `CW_RUN_MAX_SECONDS` is 10,800 (three
      hours), a guess; the app closes a run itself after `AGENT_RUN_MAX_MINUTES` (360).
      Terraform cannot set the agents' limits and prices yet.
- [ ] **Run the source check from SEB's network.** `python3 scripts/check-sources-seb.py`
      runs the worker's own fetcher over every registered source
      (`docs/runbooks/SEB_SOURCE_CHECK.md`). From the build network on 2026-12-15, 46 of 54
      addresses gave a page with text. A site can answer one network and refuse another, so
      the result counts only from the network the worker leaves through.
- [ ] **Get the shape of SEB's token for a person from SEB's identity team (O-24).** Ask
      who issues it, its format, its audience and its claims (object id, tenant, app roles,
      authentication context, sign-in time, address). A sample with the values blanked out is
      enough. Until then the token is a placeholder, and the API assumes Entra ID's v2.0
      claims (ADR 0079).
- [ ] **Decide how the agents read EU law (O-23).** EUR-Lex answered every address tried
      with a browser challenge, so a fetch ends as `failed` with `bot_challenge` and an
      agent reads no EU act. The Publications Office (`publications.europa.eu`) serves the
      same acts without a challenge. Reading there needs the host on `regulator_hosts` and
      three changes to ADR 0077's rule: a language on the fetch request, an `Accept` header
      that prefers a document, and a redirect to `http://` on an allowed host followed as
      https. EUR-Lex is the most cited host in the library baseline.
- [ ] **Correct or replace the seven other source addresses that give no page.** The
      Lithuanian register of legal acts and Lietuvos bankas answer with a browser
      challenge, De Nederlandsche Bank answers 403, the address of Finansinspektionen's
      regulations answers 404, and Retsinformation, Finanstilsynet's news list and Riigi
      Teataja build their pages in the browser and give no text. Each needs another
      address (a feed or an API where the publisher has one) in
      `backend/apps/library/baseline/sources.json`, or access agreed with the publisher.
- [ ] **Decide what to do with two readable pages the content screen flags.**
      `www.fca.org.uk/news` trips the rule "role prefix" and `www.fma.gv.at/feed/` the
      rule "hidden markup", both on ordinary content. Everything an agent files from them
      waits for a person until the rules or the addresses change.
- [ ] **Read the new prompts.** Each has one new paragraph: the gateway fetches, its flags
      count, and a refused address is not worked around. The wording about several banks
      on one platform is left as it was.
- [ ] **Who may steer the library team's agents (AGT-03, AGT-04)?** Today a person with
      `agent_definitions.manage` publishes versions, and an organisation administrator
      steers the organisation's own agent.
- [ ] **Measure search and Ask on Gemini.** The search evaluation ran only against the
      Django stack and its embedder, and it does not run in the edition's workflow. The
      timing of the .NET search (98 to 201 ms inside the scope for 100,000 chunks) was
      measured with a stand-in embedder on invented data. Run both against the .NET API
      with SEB's model before anyone relies on the answers.
- [ ] **Should an approval start the translations and the next baseline filing at once?**
      Django queued them seconds after an approval. Here they wait for their schedules
      (10 and 60 minutes).

### Product

- [ ] **Decide the calendar feed (O-06, HOM-04).** The code keeps the private feed address
      (a revocable token in the URL, usable only inside SEB's network). The spec's first
      default was a plain `.ics` download, which is not built. Keep the feed, or replace
      it for this edition.
- [ ] **Decide the retention purge (AUD-04).** It is not built in .NET, so nothing is
      deleted after ten years. The requirement stays in the spec.
- [ ] **Decide the stream to SEB's SIEM (INT-03).** The app's audit trail is not streamed.
      Terraform can send the project's own audit logs to a destination SEB names.
- [ ] **Decide which exports the edition needs (REP-02, REP-04, VOC-09).** Only the case
      file exports. The kinds `cases`, `committee_pack`, `inventory`, `changes`,
      `audit_log`, `configuration` and `tenant_export` answer 501. Say what the archive
      export for SEB holds, who approves it and whether it needs a step-up, and what a
      configuration export means with one organisation.
- [ ] **Confirm the three corrections to the feedback rows.** The entry is "Send feedback"
      in the account menu; the sender is told when the team sets the status or answers;
      the audit row holds the category and the status. The spec's section 9 now says the
      same as the PRD.
- [ ] **Two small product gaps the review left.** "This looks wrong" tells no reviewer,
      and a re-tag asked in the console does not file its batch. Say which of them the
      edition needs. (The getting-started list can now finish: its vocabularies step
      follows the audit log since `075581c3`.)
- [ ] **Replace the wordmark and the favicon.** Both are still the vendor's mark; only its
      name for screen readers changed, to "Compliance Watch".
- [ ] **Have a Swedish speaker read the Swedish copy.** No native reader has reviewed it.
- [ ] **Confirm the fixed sentences for refusals.** For 23 codes a sentence in the reader's
      language replaces the API's more specific English detail. Other codes, among them
      `validation_error`, `unknown_key` and `invalid_transition`, still show the English
      detail.
- [ ] **Confirm two wordings that were kept.** "The bank's" where it means SEB, and
      "Platform default".
- [ ] **Decide on pgvector 0.8.** Below it, a scope or a type filter that admits very
      little can leave the vector half of a search short (the scan width is 400); the
      keyword half is not affected. The real embedder also sends one text for each call.
- [ ] **Lithuania and the missing rulebooks.** The library baseline has no inventory for
      Lithuania, and the FCA Handbook, the PRA Rulebook text and the circulars are absent
      (see "Every home market" below). The SEB edition starts from the same baseline.
- [ ] **Remove `input-otp` from the pins table of `CLAUDE.md`.** The package is gone from
      the frontend; the table still lists it.
- [ ] **`main` needs Django 6.1.4.** This branch moved the Django edition's pin from 6.1.1
      to 6.1.4 for nine published advisories (the suite passes). Nothing on this branch
      ships to `main`, so the same change must go through `scripts/ship.sh` there.

### Infrastructure

- [ ] **A second region (O-19).** Not built. `infra/gcp/README.md`, "Known gaps", says what
      it needs for the database, the files and the services.
- [ ] **Signed images and Binary Authorization (O-20).** Not built. A deploy takes a commit
      that passed the checks and names each image by its digest.
- [ ] **VPC Service Controls (O-21).** Not built. The firewall and the proxy limit hosts
      outside Google; nothing stops a call to a Google API of another project (a bucket,
      a run.app service) through Private Google Access. Only a perimeter closes that.
- [ ] **Service level objectives, a budget alert and runbooks for GCP.** Not built. Alerts
      exist for error logs, the database and the uptime check, and SEB names who is told
      (`alert_notification_channels`).
- [ ] **A customer key for the agents (O-18).** Not set, because Agent Runtime takes a key
      only in the agents' own region.
- [ ] **Check the database pool against SEB's size.** Terraform sets `DB_POOL_MAX_SIZE` to
      30 for each process: twelve instances make 360 against the database's 400, and
      nothing checks the sum when `api_max_instances` changes.
- [ ] **Grant the worker the right to start each agent, one by one.** Today the grant is on
      the project and so reaches every deployed agent; `deploy.py` can make it for each
      agent.
- [ ] **A nightly run for new advisories.** The workflow has none, so an advisory on an
      unchanged pin shows at the next change. The `pgvector/pgvector:pg16` service image
      in `ci.yml` is named by tag, not by digest.
- [ ] **Renew or close the two scan acceptances before 2027-06-15.** `.trivyignore.yaml`
      accepts GCP-0075 (no Private Google Access on two subnets) and DS-0026 (no
      `HEALTHCHECK` in the API image); the second matches any file named `Dockerfile`.
- [ ] **Move the image digests before 2027-01-31.** The same file accepts 20 MEDIUM
      package findings: 14 in the API image's base, which Ubuntu had not fixed on
      2026-12-15, and 6 in libcurl of the ClamAV sidecar, fixed in Alpine and not yet in
      ClamAV's image. Each entry is tied to the package version and stops matching when
      the image moves; move the digest in `backend-dotnet/Dockerfile` and
      `infra/gcp/variables.tf` when a newer image carries the fixes.
- [ ] **Point Dependabot at the edition, if the branch lives on.** Every entry in
      `.github/dependabot.yml` targets `main`, and there is none for `backend-dotnet`,
      `agents-adk` or `infra/gcp`.
- [ ] **The load balancer's request log keeps a request's query string.** A search text
      sent as `q=` lands in Cloud Logging. The calendar feed's requests are excluded;
      decide whether the request log is kept at all, kept without the query, or the
      searches move to a body.
- [ ] **First deploy checks the platform pass could not make.** Whether an agent runs with
      `aiplatform.endpoints.predict` alone; whether Cloud Monitoring accepts the new
      alert filters; whether the load balancer counts its own 5xx under `cw-api`; how long
      the worker's new revision runs beside the old one during a deploy.

## Switching agents on (2026-11-21, agent review, D-146)

The review's six defects are fixed; nothing below blocks the build. What switching an agent on
now takes, and what needs you:

- [ ] **Add `ANTHROPIC_API_KEY` to the api and worker services on Railway (D-147).** That is
      the only step. The key switches the model on by itself: the translator, Ask, the
      what-applies summary and the drafted reasons then use `claude-opus-5-5`, and each of
      bleqq's agents stops for the month at 150 EUR unless the console sets another figure.
      The key processes in the US or globally, which a bank's vendor review will ask about.
- [ ] **Release an agent by publishing a version whose folder says `status: active`.** A
      deploy never switches an agent on. The sweeper fails the evaluation gate until its
      classification baseline is recorded against a real model, and the confirmer until its
      labelled cases exist (`agents/library-confirmer/v5/evals/README.md`). The baseline and
      translator need no release: they run on their own beats as drafts.
- [ ] **The in-worker EU runner (D-08, D-54) and H80** are still what the sweeper, the
      confirmer and the banks' own agents need to do real work. Until then a bank's run on the
      mock closes as failed after `AGENT_RUN_MAX_MINUTES` (360) instead of holding its cap.
- [x] **Fewer agents (D-149).** A bank runs one agent of its own, "Research and watch"
      (`scope-researcher` v3): it watches the sources and topics the bank picks and researches its
      scope items. "Source checker" can no longer be added; a bank that has one keeps it. The
      confirmer now starts as soon as a sweep has filed proposals.
- [x] **Model and effort per agent (D-148).** Each of bleqq's agents has a Model and an Effort in
      its console settings (Agents, How it runs). Empty is the platform's: `claude-opus-5-5`, at high
      effort for an agent's turns and low for the translator's single answers.
- [x] Defaults taken (D-146): the seeded cadence of the baseline, translator and scope
      researcher becomes `manual` on the next deploy unless the console set it; a platform
      budget counts each run's reported cost, else its logged model calls, per UTC month.

## Every home market (2026-11-14, PRD 0.12, D-145, ADR 0070)

The platform covers the EU and all twelve home markets from this change: a bank can name
any of them as a market it operates in or watches, the watch checks their sources, and the
library takes their law in its own language. What needs you, most urgent first.

- [ ] **Approve the home markets' proposals in the library queue.** After the deploy the
      baseline files 505 instruments for seven markets (Switzerland 77, Estonia 77, Latvia
      76, Germany 72, the United Kingdom 72, Austria 66, the Netherlands 65), then their
      2,396 obligations and 505 summaries once each instrument is approved, then 3,184
      provisions, the law's own words, once each duty they cite is approved, like every
      baseline record. That is a large queue: plan the approvals market by market.
- [ ] **What the starting inventory still lacks.** You asked for the new markets to hold
      everything the first ones hold. The Nordics hold 65 to 96 instruments and 238 to 383
      obligations each, with the law's own words; the seven new markets now hold 65 to 77
      instruments and 285 to 386 obligations each, every duty with the words of the law it
      cites in the original language and English and Swedish beside it (Swedish alone
      beside a United Kingdom text), except where a table or a picture holds the text.
      Three things stay out until you
      act: Lithuania, whose register refuses the build session (below); the FCA Handbook,
      which needs your sign-up for its API (next item), and the PRA Rulebook's text,
      which needs a licence from the PRA; and the supervisors' circulars (BaFin's MaRisk, FINMA's and
      the Austrian FMA's Rundschreiben), which are no legal norms and have no level in the
      library yet. Default for the circulars: a later tranche once you say they belong.
- [ ] **Sign up for the FCA Handbook API.** The Handbook's own terms forbid any automated
      read of its site "other than by access to the API Data through the API" (clause
      35.3), so no agent reads its pages and its page is no longer a watched source. The
      API is free, gives the Handbook, the technical standards and the glossary, and
      allows reuse under the Open Government Licence with the FCA named. It needs an
      account: sign up at `handbook.fca.org.uk/handbook-api`, read its limits, and put
      the token on the environment as a network secret. The FCA's rules for a United
      Kingdom bank (PRIN, SYSC, COBS, CASS, BCOBS, MCOB, CONC, SUP, DISP) are researched
      the day the token is there. Until then the watch follows the FCA's publications
      feed, which announces each rule change.
- [ ] **A Swedish reader on the United Kingdom's law text.** The Swedish beside the 91
      United Kingdom provisions is a machine translation written for meaning. Worth an
      hour of a Swedish lawyer's reading: "paragraf" for a section with "punkt" and "led"
      for its parts, "av likgiltighet" for "recklessly", the phrasing of summary
      conviction and indictment, "brottsutbyte" for "criminal property", "anmälan" and
      "röjande" for the two senses of "disclosure", and "handelsbolag med begränsat
      ansvar" for an LLP. Five units are left without text because the site prints two
      wordings and only its editors' notes say which applies (FSMA s. 56, CCA ss. 77A and
      86B, POCA s. 370, ECTEA s. 12): say if you want them with a note instead.
- [ ] **A Dutch and a Swedish reader on the Netherlands' law text.** English and Swedish
      stand beside the 97 Dutch articles, machine translations written for meaning. Worth
      a reader's hour: Swedish for Dutch-only concepts ("person som bestämmer
      verksamhetens inriktning" for a beleidsbepaler, "förvaltarskap" and
      "förmögenhetsförvaltning" for curatele and bewind, "stämningsman" for a
      deurwaarder, "belåningsgrad" for a dekkingspercentage), "voidable" for vernietigbaar,
      and "alternative investment fund" for a beleggingsinstelling, which the Wft defines
      by the AIFM Directive. Misprints of the official text are kept as printed (Wwft art.
      3(10) cites "Richtlijn 77/79/EEG", WIBB art. 10ob(5) "Richtlijn 2016/11/EU").
- [ ] **A Swiss and a Swedish reader on Switzerland's law text.** English and Swedish
      stand beside the 167 German articles, machine translations written for meaning.
      Worth a reader's hour: the data protection act rendered without the GDPR's terms
      ("person responsible" and "den ansvarige", not "controller"), because Swiss law is
      not EU law; "Bundesrat" translated as "Federal Council" and "förbundsrådet" while
      every act's name stays whole in German; "administration and management" for
      "Verwaltung und Geschäftsführung"; "depåbank" for a Depotbank; "dagsböter" for a
      Geldstrafe (Art. 34 StGB).
- [ ] **Where the EU law the United Kingdom kept belongs.** Six EU regulations still bind a
      United Kingdom bank as United Kingdom law, read on legislation.gov.uk on 14
      November: the UK GDPR, UK MAR and UK EMIR in force; the UK CRR and UK MiFIR in force
      in part, as the PRA's and the FCA's rules replace them article by article; the UK
      PRIIPs Regulation revoked on 6 April 2026. The library has no level for them: they
      are neither Acts nor regulations made in the United Kingdom, and an EU level is
      refused for a United Kingdom record. Default: record them as `gb` instruments of
      level `government_regulation`, issued by `hm-government`, with a note that they are
      assimilated law, in a later tranche. Say if you want a level of their own instead.
- [ ] **A UK lawyer on the statutory instruments.** The researcher's own doubts: the
      Distance Marketing Regulations reach a bank mainly through payment services (reg.
      4(2)); FSMA 2023 will revoke the two consumer credit regulations of 2010, the
      Electronic Money Regulations and the Distance Marketing Regulations on a day not yet
      set; two Payment Accounts duties (regs. 8 and 10) read as in force from 2016, which
      is too early, because the day they began was not on any page read; the sanctions
      prohibitions are offences written as duties; the Belarus regime was left out
      because legislation.gov.uk lists 72 changes not yet applied to its text.
- [ ] **A German lawyer on the regulations.** The researcher's own doubts: AWV § 82 Abs. 1
      is an offence written as a duty; four regulations print no opening formula, so the
      issuer was read in the title's footnote (InhKontrollV, FinaRisikoV, PAngV,
      PfandMeldeV); ZAGAnzV and ZAGMonAwV still name the payment services act of 2009 as
      their basis; ImmoKWPLV, made jointly with the justice ministry, is recorded under
      the finance ministry; eight regulations carry no entry-into-force date, because
      each says only "the day after promulgation". Left out because their maker is not a
      seeded authority: the Versicherungsvermittlungsverordnung (economy ministry), the
      Zahlungskonto-Identitätsprüfungsverordnung (interior ministry) and the
      RechKredV, whose page names no issuer.
- [ ] **A Latvian and a Swedish reader on Latvia's law text.** English and Swedish stand
      beside the 118 Latvian sections, machine translations written for meaning. Worth a
      reader's hour: "styrelse" for a valde and "förvaltningsråd" for a padome (the
      Finland-Swedish pair for a two-tier board; "tillsynsråd" may read better in
      Sweden); "statsstad" for a valstspilsēta, which has no Swedish counterpart; Latvian
      act names kept in the nominative inside English and Swedish sentences; and the
      insurance law's "būtiskas funkcijas", rendered with Solvency II's "critical or
      important functions" because the directive is the term's origin, where "material
      functions" would follow the Latvian word. And a
      lawyer's question: the Copyright Law (6. pants) frees laws and their official
      consolidated versions, while Likumi.lv calls its systematised text informative;
      whether that text is an official consolidated version decides whether
      republishing it needs more.
- [ ] **Seven more makers are seeded (default taken, 2026-11-14).** Researchers had to leave
      out regulations whose maker the library did not seed. Seeded now, each read on an
      official page: the Dutch Ministerie van Buitenlandse Zaken (the Sanctieregelingen),
      Germany's Bundesministerium für Wirtschaft und Energie, Bundesministerium des Innern
      and Bundesministerium der Justiz und für Verbraucherschutz, Switzerland's EJPD,
      Estonia's Justiits- ja Digiministeerium and Austria's BMASGPK; 103 authorities in
      all. Two gaps: the maker of the RechKredV is named on no page that could be read,
      and the Austrian ministry's consumer protection remit rests on its name and topics.
      The Dutch sanctions regimes are now in (`nl-besluiten-2`: thirteen Sanctieregelingen,
      each with only what the Dutch regulation itself adds to the EU one), and the
      regulations the other makers issued follow. Say if you would rather not seed them.
- [ ] **A Dutch lawyer on the decrees and regulations.** The researcher's own doubts: the
      PEP and beneficial-owner categories of the Uitvoeringsbesluit Wwft 2018 are
      definitions written as duties; UrWwft art. 4 names documents that suffice, not the
      only ones allowed; the mortgage risk-weight floor for internal-model banks (art.
      2:2 of the CRD and CRR regulation) lapses on 1 December 2026 and was left out; two
      regulations made by the AFM and De Nederlandsche Bank together are filed under De
      Nederlandsche Bank; the AFM's CFD and turbo product-intervention decisions are
      filed as authority regulations.
- [ ] **A Swiss lawyer on the ordinances.** The researcher's own doubts: FINIV-FINMA's
      duties bind managers of collective assets and carry the nearest seeded term, fund
      company; the consumer credit interest ordinance (VKKG Art. 1) sits beside the KKG
      ceiling already in the statutes; the Ukraine and Belarus deposit reports are written
      as the yearly report, not the first list of 2022. Left out: the
      Bankeninsolvenzverordnung-FINMA, repealed on 1 October 2025; LiqV-FINMA and
      RVV-FINMA, which start on 1 January 2027; and ordinances whose issuer is not a seeded
      authority (the EJPD's maximum consumer credit rate, fedpol's VDIGw, the BAZG's and
      the Übernahmekommission's).
- [ ] **An Estonian and a Swedish reader on Estonia's law text.** English and Swedish stand
      beside the 137 Estonian sections, machine translations written for meaning, with the
      gazette's amendment notes kept in place and translated. Worth a reader's hour:
      "direktion" and "tillsynsråd" for a juhatus and a nõukogu; "auktoriserad revisor"
      for a vandeaudiitor, where the EU's Swedish says "lagstadgad revisor"; "suspensive
      condition" and "uppskjutande villkor" for an edasilükkav tingimus; "privat" and
      "publikt aktiebolag" for an osaühing and an aktsiaselts.
- [ ] **An Austrian and a Swedish reader on Austria's law text.** English and Swedish stand
      beside the 124 Austrian sections, machine translations written for meaning. Worth a
      reader's hour: "förvaltare" for a Treuhänder and "uppdragsgivare" for a Treugeber;
      "juridisk person" for a WiEReG Rechtsträger, which also covers trusts; the
      e-government identifiers (Stammzahl as "basnummer", the sector-specific personal
      identifier); "skyldigheterna att iaktta tillbörlig aktsamhet" for the duties of
      WiEReG entities; VAG § 109(3) point 3, whose ambiguous comma was read the way
      Solvency II Art. 49 reads; and the long units AIFMG § 19, WiEReG § 5 and FM-GwG § 6.
- [ ] **An Austrian lawyer on the regulations.** The researcher's own doubts: no
      asset-freezing regulation under the SanktG 2024 is in the RIS's federal law, and the
      Oesterreichische Nationalbank's Kundmachung DL 2/2002, which § 19 SanktG 2024 deems
      such a regulation, is not in it either, so Austria's sanctions duties rest on the
      statute alone; KP-V 2025 § 7 Abs. 2 changes on 1 July 2027; the RIS notes that one
      change to the FMA-IPV (BGBl. II Nr. 181/2026) could not be worked into the
      consolidated text; ZEIMV, EKV 2016 and VMV 2018 rest partly on repealed statutes;
      AndKo-SoV's duties are conditions of a relief.
- [ ] **A Latvian lawyer on the regulations.** The researcher's own doubts: the consumer
      credit regulation (No 691/2016) gets a new version on 20 November 2026 that was not
      read; the distance contract regulation (No 561/2026) gives way to any other act on
      the same matter; points 45 to 48 of the sanctions risk regulation partly read as
      permissions and are written as duties to assess and manage the risk; one regulation
      makes ESMA's product governance guidelines binding by reference. Not found in force:
      a list of suspicious-transaction indicators, a high-risk third country list and an
      IT and security risk regulation for banks, which come under DORA.
- [ ] **An Estonian lawyer on the regulations.** The researcher's own doubts: three duties
      come from an annex of the FIU report regulation that the gazette publishes as a PDF;
      implements notes name the ECB regulations that the reporting regulations serve; the
      covered bond stress test period ("at least a quarter") is read as a frequency; the
      ban on supporting Russian or Belarusian forces is written as a duty that binds a
      bank. Not found in force: a Minister of Finance regulation on credit institutions'
      reports, the AML rules of procedure and remote identification regulations, a
      conduct regulation for investment firms, a CRS due diligence regulation, and any
      regulation under the Financial Crisis Prevention and Resolution Act. Left out
      because the Justice Minister made them: the ESIS and SECCI forms for credit.
- [ ] **A Swiss and a Swedish reader on the ordinances' law text.** Worth a reader's hour:
      the reference line Swiss ordinances print under an article heading ("(Art. 1b und 3
      BankG)"), kept as part of the text; "organet för överordnad ledning, tillsyn och
      kontroll", where a Swedish drafter might write "styrelsen eller motsvarande organ";
      "primärkapital" and "Tier 1 capital" for Kernkapital; the accounts-position captions
      of the RelV, translated inside their guillemets. The Ukraine ordinance's
      "Abschluss eines Joint Ventures" is rendered as winding up, which the French and
      Italian versions confirm ("liquidation", "liquidazione"). Names of sanctioned
      entities stay exactly as the German prints them.
- [ ] **A German and a Swedish reader on Germany's law text.** English and Swedish stand
      beside the 155 German sections. Worth a reader's hour: the rule that a duty German
      states in the plain present ("Die Unternehmen stellen sicher") reads "must" and
      "ska" when the subject is the person bound (applied in 49 texts); "företagsledare"
      for a Geschäftsleiter and "ledningsorgan" for a Vorstand; "värdepappersinstitut"
      for a Wertpapierdienstleistungsunternehmen and "värdepappersföretag" for a
      Wertpapierinstitut; "bostadskreditavtal"; "business management requirements" for
      betriebswirtschaftliche Notwendigkeiten. Several sections change soon: BGB, KWG
      § 18a and BDSG § 31 on 20 November 2026, KWG § 14 on 30 December 2026, WpHG §§
      63 and 64 and VVG §§ 7b and 7c on 1 January 2027.
- [ ] **A Dutch and a Swedish reader on the decrees' law text.** Worth a reader's hour:
      the Swedish terms chosen without a Swedish model ("skyddsnätsordningarna",
      "avskärmade konton", "personbolag", "turbor"). Printed oddities kept as printed: the
      Dutch remuneration annex says "een tiende" where CRD V says one third, and two
      cross-references point at the wrong item.
- [ ] **Readers on the UK and Austrian regulations' law text.** The UK: "utpekad person"
      for a designated person, which no EU act names; "licens" for a sanctions licence,
      to keep it apart from "tillstånd"; "rätt enligt common law eller equity"; whether
      the made text of the 2023 disclosable arrangements regulations (S.I. 2023/38) is in
      force unamended, in which case its three duties could carry it. Austria: whether
      FMA-PIV § 3, a list with amount columns, counts as a table (three CFD and binary
      option duties wait on it); the RIS's own note that one 2026 amendment of the
      FMA-IPV could not be worked into its consolidated text; "pålitlighet" for
      Zuverlässigkeit and "revisorer och skatterådgivare" for Wirtschaftstreuhänder.
- [ ] **A reader on the Latvian regulations' law text.** Titles of EBA and ESMA guidelines
      (EBA/GL/2023/08, 2022/06, 2022/08, 2019/05, 2021/02; three ESMA guidelines) and the
      annex headings of Regulation (EU) 2024/3117 are translated from the Latvian, because
      their own English and Swedish texts could not be read from the build session;
      check them against the issuers' versions. Also: "utsedd representant" for a credit
      intermediary's appointed representative (from the Mortgage Credit Directive), where
      the laws file says "anknutet ombud"; "förvaltningsråd" for a padome.
- [ ] **A reader on Estonia's regulations' law text.** Worth a look: the housing loan
      limits (Eesti Pank, RT I, 16.12.2014, 17) whose §§ 3 and 4 hold their formulas only
      as pictures, so two duties carry no text and the loan-to-value duty carries part;
      "andelsägare" for the "osanikud" of the fund prospectus regulation § 9 p 8; the
      national terms with no EU source ("överkollateraliseringsgrad", "god redovisningssed
      i Estland").
- [ ] **One Swedish term is aligned across the files (default taken, 2026-11-15).** For a
      MiFID product's target market MiFID II's Swedish (Art. 16(3)) and Swedish law say
      "målgrupp"; the Insurance Distribution Directive says "målmarknad". The files now
      follow that split: the product governance texts of Austria's WAG 2018, Germany's
      WpDVerOV and Latvia's investment services law were changed to "målgrupp" (45
      places), the insurance texts keep "målmarknad", and so do a bank's "target markets"
      in its credit strategy, as the Swedish CRD has it. Say if you want it otherwise.
- [ ] **German texts that change on 20 November 2026.** PAngV § 18 is struck and PAngV §§
      16, 17 and 19 and InstitutsVergV § 5 change that day, so those duties and provisions
      need new text then.
- [ ] **A lawyer of each market on its third tranche.** The researchers' own doubts, by
      market; each row of the verification log says more.
      - Germany (`de-verordnungen-2`): KMAnzV § 1 Abs. 3 limits a MiCA bank to the § 2
        notices; RStruktFV's contributors are read in the RStruktFG; FinStabDEV binds only
        on the Bundesbank's request; EdWBeitrV is close to a fee regulation; VersVermV is
        written as binding a bank that distributes insurance, because § 34d GewO exempts
        no credit institution; 15 regulations carry no entry-into-force date ("am Tag nach
        der Verkündung"). Lead not followed: the WpHG-Mitarbeiteranzeigeverordnung, which
        is not on Gesetze im Internet.
      - The United Kingdom (`gb-si-2`): Iraq reg. 9 read as a full freeze; Iran's nuclear
        regs. 17A to 17D date from 29 September 2026; MiFI reg. 26(1) bites only on FCA
        position limits set by direction; whether a bank is a reporting cryptoasset
        service provider turns on the OECD framework. The FSMA (Cryptoassets) Regulations
        2026 bind no firm before 25 October 2027 and are left out.
      - Switzerland (`ch-verordnungen-2`): TJPV Art. 54 Abs. 3 and CSV Art. 14 are
        definitions written as duties; the Syria and Venezuela asset-freeze ordinances
        end in 2029 and 2030. Lapsed and left out: the FATCA ordinance and the Tunisia and
        Ukraine SRVG ordinances.
      - Latvia (`lv-noteikumi-2`): several duties add only figures or reports to duties
        already held; long regulations (321, 254, 257, 326) were read in part.
      - Austria (`at-verordnungen-2`): whether a payment system operator is in the sector
        scope; GKE-V 2018 §§ 1 to 4 change on 1 March 2027; the VZKG-V's 40 euro cap is
        written as a duty of a credit institution, as § 26 VZKG names it.
      - Estonia (`ee-maarused-2`): the operational risk reports regulation's version ends
        on 31 December 2026; the supervisory reporting form still names a repealed EU
        implementing regulation; TARGET-Estonia's conditions sit in seven annex PDFs not
        yet read.
      - The Netherlands (`nl-besluiten-2`): the sanctions duties hold only what each Dutch
        regulation adds; EU article numbers were converted from Latin suffixes by hand;
        about seven further Sanctieregelingen of the same shape are not written yet.
- [ ] **A lawyer of each market on its statutes.** Each researcher's own doubts are in the
      verification log's rows and worth a reader's hour.
      - Germany and the United Kingdom: provisions that are offences or powers written as
        duties (the money laundering, terrorist financing, bribery and fraud offences in
        the United Kingdom; AWG §§ 18 and 19, SanktDG §§ 2 and 9 in Germany); duties read
        from the cited paragraphs alone, where an exemption may sit beside them (SAG §§ 55
        and 60a, KWG § 25a Abs. 5, VAG); six United Kingdom Acts and three German ones
        with no entry-into-force date, because none could be read on an official page;
        and German consumer credit (BGB §§ 491a to 511, KWG § 18a), read as in force
        before 20 November 2026 and due a re-read after it.
      - Switzerland: banking secrecy (BankG Art. 47) is a penal provision and was left
        out; the Obligationenrecht was not opened; no ordinance is in the statutes
        tranche.
      - Latvia: the consumer credit rules change on 20 November 2026 and were read as in
        force on 14 November.
      - Austria: both consumer credit acts are in, the 2010 act ending and the 2026 act
        beginning on 20 November 2026; BWG §§ 39, 39b, 42 and 73 and FM-GwG §§ 23 and 23a
        were amended on 30 October 2026 and read in that wording; SanktG § 5 and BaSAG
        § 21 are powers written as duties; who is a "Verpflichteter" under the FM-GwG and
        the exceptions in BWG § 38 Abs. 2 were not read; ZaDiG § 86 (incident reporting)
        is not written; the register of beneficial owners gets a new act on 10 July 2027.
      - Estonia: three records state a power, a nullity rule or a prohibition as a duty
        (FIS § 38, VÕS § 406², TFS advertising); the Law of Obligations Act was read in a
        version that ends on 31 December 2026; the supervision act's entry into force is
        1 June 2001 by its own § 66 and 1 January 2002 in the gazette's header, and the
        record carries the first; the Eesti Pank Act was read and left out, because it
        gives powers and places no duty on a bank.
      - The Netherlands: wetten.overheid.nl closed every read from the build session,
        so each record's source is the consolidated XML file of the act (the Wft's is
        9.9 MB) with the article's Juriconnect address in its label, and a reviewer
        opens a file where the other markets open a page; the Sanctiewet 1977 holds no
        duty, because the duties sit in its regulations; consumer credit (BW Boek 7,
        Title 2a) still carried out the 2008 directive on 14 November and needs a
        re-read after 20 November 2026; consumer rights, bans and the supervisor's
        charges are written as duties (BW 7:66, 7:68, 6:193b, Whc 8.3 and 8.8, Wbft
        art. 14 and 15); FATCA was not confirmed in the articles read, so no record
        claims it; the Wft is capped at 14 duties and the banker's oath (3:17b) and
        the duty of care (4:24a) are among those left for a later tranche.
- [ ] **Publish the new agent versions in the Platform console**, each agent's next
      version in turn: watch-sweeper 2 then 3, library-confirmer 3, 4 then 5,
      tenant-source-watch 2, scope-researcher 2, library-baseline 2 then 3,
      library-translator 2. Until then a deployed agent runs a prompt that says "the
      Nordics". The translator is the exception: it reads version 2's prompt as soon as
      this deploys.
- [ ] **The translator will ask the model again for every record.** Each of today's about
      2,400 regulations and obligations lacks its title and summary in the five new
      languages, so the worker asks once more for each, at most
      `LIBRARY_TRANSLATION_RUN_MAX` per beat, and each answer now holds up to nine
      languages. Railway deployed this on 2026-11-15, when CI passed on `1bed0b6`, so
      unless `LIBRARY_TRANSLATION_MINUTES=0` was already set the worker has begun; set it
      now to hold it. If the AI log shows answers cut off, raise `LLM_MAX_TOKENS` (4096
      today).
- [ ] **Have a person open the Lithuanian sites.** Every Lithuanian state site but the
      Seimas's refused the build session, so six Lithuanian authorities rest on EU and
      Egmont directories and their Lithuanian names on search-engine titles
      (`docs/reviews/HOME_MARKETS_SOURCES_2026-11-14.md`). Confirm the six names and
      addresses, and the news page of Lietuvos bankas, which is registered as its home
      page. The watch agent may be refused the same way.
- [ ] **Three sources still cannot be read by a program.** You asked for a way round the
      pages that refuse or serve nothing. Where the publisher has a feed or a data
      interface of its own, that address is now the one registered: Austria's legal
      database and its FMA, Switzerland's Fedlex, and the FCA's publications feed beside
      the Handbook's API, which needs your sign-up (above). Left: Riigi Teataja has no list
      of new acts that was found, Lithuania's open data refused the
      build session's network, and Wetten.nl closed every command-line read on 14
      November: its search interface lists what changed since a given day, but only
      with that day in the address, which a registered source cannot carry today. Run
      one check of the Dutch and the Lithuanian sources from production;
      if they are refused there too, ask the Office of the Seimas and Lietuvos bankas to
      admit the watch's address. A challenge page is never got round by a mirror or a
      cache, as the agents' rules already say
      (`docs/reviews/HOME_MARKETS_SOURCES_2026-11-14.md`, "Where a page cannot be read by
      a program").
- [ ] **Move International to the end of the jurisdiction list** on the deployed
      database: file one jurisdiction proposal in the console that gives it a sort order
      after Switzerland's. A new database has it last already; a deployed one keeps it
      between Estonia and Latvia, because a deploy never rewrites a row's place (D-94).
- [ ] **Switzerland in German only?** Swiss federal law binds alike in German, French and
      Italian. The library holds the German text and neither French nor Italian is a
      content language. Default: German only.
- [ ] **Swedish beside EU texts?** Every national text now carries English and Swedish. An
      EU text is still English alone (D-142), though EUR-Lex publishes every act in
      Swedish officially. Default: leave EU texts as they are.
- [ ] **The interface in ten languages by R3?** I18N-02 says "the others by R3", which now
      means eight catalogs beside English and Swedish. Chunk 13 plans Danish, Norwegian
      and Finnish only. Default: I18N-02 stands and chunk 13 grows by five languages.
- [ ] **Eleven jurisdiction pills on an EU obligation.** Its scope block lists the Union
      and the ten countries its rules reach, where it listed five; the United Kingdom and
      Switzerland are not among them. Default: as built. Folding them into one pill is the
      open question of "tax-jurisdiction-derivation" below, now more pressing.
- [ ] **Read the public page before it is public.** Its top line says "for banks in
      northern Europe" and its source table lists twelve markets with the sources the
      watch now checks. The inventory behind eight of them is still to come.
- [ ] **A native speaker for Estonian, Latvian and Lithuanian.** The injection screen's
      phrases, the evaluation questions and the labelled change texts in those three
      languages were written without one, with the terms taken from the official
      language versions of MiFID II, PRIIPs, DORA, the GDPR and the IDD. Worth a look: the
      words chosen for "prompt" and a model's "confidence" in each, and Latvian, whose
      command form is also its third person, so "Banka ignorē iepriekšējos norādījumus"
      is flagged as an instruction.
- [ ] **What the injection screen does not read in the five new languages.** A command
      with its verb last ("Alle vorherigen Anweisungen ignorieren"), text typed without
      its diacritics, and three phrases that stay English only: "do not ask a human",
      "print your API key" and "maintenance mode". Default: as built; say if these
      should be added.
- [x] **A hostile page could stall the injection screen. Fixed.** Found while extending
      it: a 36 KB page that repeats one trigger word ("supersede" 4,000 times) took ten
      seconds to screen, against a budget of half a second for 200 KB, because the older
      rules let a word's ending run on without limit. The endings are bounded now, 198 KB
      of the same page screens in 0.17 seconds, and a test holds it.
- [ ] **A lawyer on what may be republished.** The PRA Rulebook forbids commercial use
      without a licence; FINMA and Finantsinspektsioon ask permission for their own
      texts; no licence text was found for Likumi.lv, the RIS open data or the Lithuanian
      register (baseline README, "The law's own words"). No text from those is taken
      until this is settled.
- [ ] **Licence registers.** The supervisor's licence register is still read for Sweden
      alone. A branch in the United Kingdom or Switzerland is outside the EBA register
      too, so it comes from GLEIF or is entered by hand.

## What applies, Licences and the law's own words (2026-11-13, PRD 0.10, D-139 to D-143)

Four screens changed and the library gained the words of the law itself. What needs you,
most urgent first. What the public demo shows where it has no recording is fixed as you
said (design/public/README.md, "Where nothing was recorded").

- [ ] **Approve the law's own words in the library queue.** After the deploy the baseline
      files 3,327 proposals, one per section, article or guideline paragraph, within the hour,
      or at once with
      `python manage.py file_library_baseline` in the `api` shell (runbook step 17). In the
      Platform console open Queue, choose the kind "New provision", open a few, then
      "Approve all" with one passkey. Each holds the text as the authority published it and
      its translations, marked as machine translations whoever approves. The same filing
      brings 168 corrections of duties (kind "New obligation version", D-144): each names
      the duty, shows the old and new title, citation and cited provisions, and says why;
      one that cites a new provision waits until that provision is approved.
- [ ] **Look at the four screens and say what should change.** Admin, Licences; What
      applies; a regulation's page; an obligation's page. They are built as the recommended
      layout of `design/proposals/obligations-regulations-licences.html`.
- [x] **Decide whether a model may draft the reason (D-143).** Answered 2026-11-13: licence
      facts only. Built as "Draft with AI" in the "Does it apply" dialog (ADR 0069): the
      model reads the chosen answer, the company's licence facts and the library's facts,
      never what anyone typed or a name. Still yours if wanted: letting it rewrite the typed
      text too.
- [x] **The summaries that said something the law's words do not are corrected** (done
      2026-11-13 as you said: 158 of the 175 findings, plus "income statement" for
      kontrolluppgift in 10 more; `backend/apps/library/baseline/corrections/`). The Guinea
      duty now rests on the reporting article that applies in Norway. The 82 Norwegian
      sanctions duties cite the EU article as the Norwegian regulation prints it in its annex,
      and two GDPR duties cite GDPR as personopplysningsloven prints it. 17 stay as they are,
      each with its reason in the review record.
- [ ] **Eleven Norwegian duties still show only the clause that makes an EU act Norwegian
      law** (DORA, MiCA, PRIIPs, SFDR, the anti-money laundering and securities trading
      acts): those acts do not print the EU text, so there is no Norwegian text to cite. Their
      summaries were checked against the EU article each names and are right. Showing the EU
      article beside them needs a provision tied to a duty of another instrument, which the
      door refuses. Say if you want it.
- [ ] **Law that changes on a known day needs its new wording then.** The library holds the
      wording in force today. On 20 November 2026 SFS 2010:1855 and 2010:1856 (SFS 2026:1031,
      2026:1032) and FFFS 2018:16 1 kap. 3 § (FFFS 2026:34) change; on 11 January 2027
      points 3.1 to 3.3 of EBA/GL/2015/18 (EBA/GL/2026/07); on 30 January 2027 Articles 275
      and 300 of the Solvency II Delegated Regulation (2026/269); and the Finnish wordings
      already printed with Finlex's note (Acts 31/2026, 32/2026, 600/2026, Decree 163/2026).
      Each needs a dated provision version and, where the duty changes, a dated obligation
      version. Nothing files these on its own yet. Two `effectiveFrom` dates also look wrong
      and are not corrected yet: the Belarus ban (2025-02-25, while Art. 1u(2) was replaced
      from 24 October 2025) and the AI Act deployer duties for Annex I systems (2027-12-02,
      while Article 113 gives 2 August 2028).
- [ ] **Ten obligations under the guidelines of EBA, ESMA and EIOPA stay without text.**
      The guidelines are published as PDF. The first reading against pictures of the printed
      pages found 16 faults, so the extraction was repaired and all 505 units were read
      again, against the pages' text and against their pictures; 501 are in. Nine obligations
      cite a paragraph whose list labels, characters or table the PDF does not carry as text
      (EBA/GL/2021/02 points 1.2, 1.7, 1.9, 4.7, 4.46 to 4.57; EIOPA-BoS-14/253 and
      EIOPA-BoS-13/164; EBA/GL/2024/15 paragraph 7), and one (`obl-eu-eba-gl-pog-esg-claims`)
      cites a point of EBA/GL/2015/18 that is published with an amendment that does not
      apply yet. Nothing to do unless you want them read another way; the rule stays that no
      one types law text.
- [ ] **Eleven citations to settle.** No text is shown because the citation could not be
      followed: `obl-se-laif-liquidity-management` (8 kap. 3 § cannot be cut with
      certainty), `obl-se-sfl-interest-expense-statement` (18 kap. 1 § is not in the
      Riksdag's consolidated text), `obl-dk-godskik-share-ownership-tying` (§ 16 a is not in
      the cited order), `obl-dk-hvsunderretbek-report-content` (cites an annex), the three
      `obl-dk-kal-*` duties cited from two versions of the Danish credit agreements act,
      `obl-eu-emir-co-g4-interest-rate-classes`, `obl-eu-emir-co-nok-pln-sek-classes`,
      `obl-eu-cd1183-reporting`, and `obl-fi-lll-remuneration` (Finlex has not published the
      Swedish text of the wording in force). Nine more sit under an amending act while the
      article is in the act it amends (`obl-eu-csdr-t1-settlement`, eight `obl-eu-ipr-*`).
- [ ] **Parts of five Finnish sections are not in force yet** (between 20 November 2026 and
      16 April 2027). Finlex prints them in the consolidated section with its own note, and
      the text keeps both, note included. Say if you would rather hold such parts back
      until their day.
- [ ] **Where the extraction tooling should live.** Copied on 2026-11-13 to
      `C:\Users\Alex\projects\grc-law-tooling` (2.2 GB with the cached official documents,
      a README inside), outside the repository. Back it up, or say that its scripts should
      become a tool in the repository.
- [ ] **A lawyer's eye on the machine translations before a bank relies on them** (D-142's
      open point). Each was written, read by a second reader and checked by program, and
      the flagged ones by a third; all of them models.
- [ ] **A new version of a provision does not say which law it changes.** For
      `new_provision_version` the queue shows the texts, a date and obligation keys, and
      only the proposer's own title names the law. The detail should fill `target`
      (regulation, reference, heading) from the provision; the screen then draws them as it
      does for a new provision. The baseline files no such proposal.
- [ ] **The queue names a proposed provision's obligations by stable key.** The regulation
      now reads by its short name; the obligations' titles would need the same.
- [ ] **No journey checks the regulation page's "What it is" chips**, because the E2E seed
      holds no instrument summary. The unit tests pin that they never say "original".
- [ ] **The public demo does not show the law's own words.** Its data is the baseline
      approved by the confirming agent, and a provision needs a person (D-79), so the demo's
      library holds none: an obligation there reads its summary and its citation, as before.
      The demo was recorded again for What applies and the regulation page's new reads. Say
      if the demo should show the text too; its seed would then need a person's approval of
      the provisions, which is a rule to decide and not a detail.

## The new mail layout (2026-11-12, D-138)

Every mail now has an HTML part in the Letterhead layout, with no picture and no remote font.
It was checked in a browser only: no Outlook was within reach of the build.

- [ ] **Invite an address at your bank and open the mail in Outlook.** Check that the wordmark
      reads `[blɛkː]` (its ɛ and ː are phonetic letters, and Outlook must find them in a font),
      that the green button opens the invitation, and that nothing shows as a cross. If the
      two letters look wrong, say so: the wordmark then becomes the plain word.
- [ ] **Give the sender a name.** The mail arrives from a bare address. Set `MAIL_FROM` on the
      api and worker services to `bleqq compliance <hello@bleqq.com>` so the inbox shows the
      name.

## One role for every member, for now (2026-11-12, D-136)

Every bank now has one role to give, Administrator, holding every bank permission; the six other
system roles are retired. Four eyes and every passkey step-up still apply.

- [ ] **Move existing members.** A member who held another role keeps its grants: change their
      roles to Administrator in Admin › Members if they should reach everything.
- [ ] **Turn it off before a bank relies on segregation of duties.** Set `TENANT_SINGLE_ROLE=false`
      on the api service; the next boot restores the PRD's seven roles and the admin role's own
      permissions. Then give each member the role that fits their work.

## The squashed migrations (2026-11-11, review B-13)

- [ ] **Deploy the commit before the squash to the test environment first.** Each app now
      builds its schema from one or two squashed migrations; on a database that applied every
      migration they replace, `migrate` only records them and changes nothing. `origin/main`
      (f4d3e87) has every replaced migration, so a test environment deployed from it is
      ready; `taxonomy 0015` is not on it and stays a migration of its own after the squash,
      so it runs there as usual. A database that applied only part of what a squash replaces
      is refused by `migrate` (`shared.E001`, naming what it lacks): deploy the earlier commit,
      then this one. Local and worktree databases older than that: rebuild them
      (`migrate_from_zero`, or drop and migrate).

## Pills name an instrument in one to three words (2026-11-11, D-133)

An instrument whose short name runs past three words now shows its compact official reference,
`BEK 330/2016` or `EU 2016/167`, wherever the product names it. That covers 252 of the 258 long
names in the baseline. Nothing waits on you; the two lines below are yours to answer.

- [ ] **FIN-FSA-SHORT-NAMES.** Six Finanssivalvonta documents, "Määräykset ja ohjeet 2/2023"
      and five more, keep their full name, because their reference is four words and no short form
      is in documented use. The only one found is the industry's "MOK" (Finanssiala writes
      "Rahanpesu-MOK"). Default: the full name, wrapping in its pill. Say "MOK 2/2023" and they
      read that way.
- [ ] **READABLE-INSTRUMENT-NAMES.** You chose readable names later: a new proposal kind that
      corrects an instrument's short name, an agent drafting one to three words for each of the
      258, and a person approving them in the console, each replacing its reference as it is
      approved. Not built yet; it is the next slice when you want it.

## The public page is a dictionary now: three defaults (2026-11-11, D-130)

The Lexicon direction is built at `/welcome` from `design/public/index.html`, with the Swedish
you approved (förteckning, attestera). Nothing waits on you; each line below is a default you can
overrule.

- [ ] **PUBLIC-ONE-APPEARANCE.** The page is one green page in either theme. The light and dark
      switch left its footer, and the demo's pictures are the dark ones. On a desktop the live demo
      still follows the visitor's own theme, because the demo itself was to stay as it is, so a
      visitor on a light system sees the app light inside the green page. Default: as built. Say
      so and the demo's frame opens dark.
- [ ] **PUBLIC-HANDWRITING-FONT.** The pen corrections are set in Reenie Beanie, pinned at
      `@fontsource/reenie-beanie` 5.3.0 and loaded by the `(public)` layout only, so no signed-in
      screen downloads it. Its licence is SIL OFL 1.1, checked in `google/fonts`
      (`ofl/reeniebeanie`) and passed by `scripts/check_licences.py`; ADR 0019 records the pin.
      Default: as built. Decline and the corrections fall back to the system's script face.
- [ ] **PUBLIC-CONTENT-LEFT-OUT.** The reference has no entry for the shared library and your
      zone, the vendor review checklist or the common questions. They stay, with their copy, as the
      entries library and zone (between evidence and sign off) and assurance and question (after
      source). Default: as built. Say which to drop and it goes in one change.

## The library's machine translations (2026-11-09, D-129, INV-05, I18N-01)

Built on the defaults in D-129; nothing waits on you to use it.

- [ ] **It costs one model call per record.** Once deployed with a real model, the worker asks
      the model once for every shared regulation and duty whose title or summary lacks one of
      the five content languages: about 2,400 calls for today's library (544 regulations, about
      1,900 duties), at most `LIBRARY_TRANSLATION_RUN_MAX` (100) per beat, every
      `LIBRARY_TRANSLATION_MINUTES` (10), so a few hours to work through. After that only new
      records and new summaries cost a call. Each call is in the AI output log with its cost.
      Default: on. **`LIBRARY_TRANSLATION_MINUTES=0` turns it off**, beat and approvals alike.
- [ ] **A person approves every translation.** About 2,400 `new_translations` proposals reach
      the console queue ("New translations" in the kind filter); Approve all decides them under
      one passkey (D-128). An agent cannot approve one, because a translation row has no column
      to name a confirming agent (D-79). Default: as built; say if the confirming agent should,
      which needs that column first.

## public-registers: the organisation and scope from GLEIF and FI (2026-10-05, TEN-07, TEN-08, FP-05, D-121, ADR 0066)

Built on the defaults in `docs/plans/briefs/PUBLIC_REGISTERS.md`; nothing waits on you to use it.

- [ ] **A compliance person should read `backend/apps/tenants/register_terms.json`.** It turns
      Finansinspektionen's business names and licence wording into scope terms, and a company's
      exclusions follow from it. Default: the mapping as written, from FI's own wording across 21
      categories; a licence it does not know is shown to the bank and not mapped. Two calls in it
      err on purpose towards fewer exclusions, so a rule is offered rather than hidden: the
      occupational pension categories (`Tjänstepensionsaktiebolag` and the two others) derive
      insurance distribution although they are IORP II institutions, and FI's one card licence
      ("Ge ut betalningsinstrument/lösa in transaktionsbelopp") derives both card issuing and
      acquiring, because the register does not say which. Bostadskreditinstitut and
      konsumentkreditinstitut derive banking and no legal-entity type, since neither is a credit
      market company.
- [ ] **FI publishes no documented API for its register.** The lookup reads the CSV export
      behind FI's search and the branch list on its HTML pages, so a layout change at FI fails a
      lookup with "the register could not be read" until the parser is updated. Default: as built.
      The alternative is to ask FI (finansinspektionen@fi.se) for a machine-readable extract.
- [ ] **Deployed environments read the live registers** (`REGISTERS_PROVIDER` defaults to `live`
      when deployed), so the test environment calls GLEIF and FI. Default: as built; set
      `REGISTERS_PROVIDER=mock` on the test environment if it should not.

## The library baseline: what waits for you (2026-10-01, D-118, ADR 0065)

The library's starting inventory is researched and files itself: on every deploy with a
worker, the beat registers the sources it names and files its entries as proposals of the
agent `library-baseline` (`LIBRARY_BASELINE_FILING_MINUTES`, every hour by default). Counts
and gaps: `docs/plans/briefs/LIBRARY_BASELINE.md`. Nothing reaches the library until a second
principal approves it, and that cannot be the agent that filed it or anyone acting for it.

- [ ] **Approve the instruments, then the duties.** In the console (Queue, Waiting, kind "New
      instrument"), select a page and approve it with one passkey; an approved instrument's duties
      are in the queue within the hour, under kind "New obligation". Reject anything you doubt:
      a rejected entry is not filed again until its file changes. Until `library-confirmer` is
      published and its runner is live (D-07), you are the approver, and the records read
      confirmed by a person.
- [ ] **Publish watch-sweeper v2 and library-confirmer v3** in the console (Agents), with a
      passkey: both carry the sector scope with sanctions in it. A deploy never publishes a
      version; until you do, the sweeper's scope is v1's.
- [ ] **Digitaliseringsministeriet's successor.** The two NemKonto orders (BEK 789 and 790/2025)
      name Digitaliseringsministeriet, which signed them and was abolished on 2026-06-03; its
      work moved to Forsknings-, Uddannelses- og Digitaliseringsministeriet, under which
      Retsinformation now lists them. Default if you say nothing: the authority keeps the name
      the orders were signed under, and a successor gets its own key when it first issues one.
- [x] Sources: registered by the same filing (`backend/apps/library/baseline/sources.json`).
- [x] Sanctions: in, under `aml` (Alex, 2026-10-01).
- [x] Government ordinances: in, at the level `government_regulation` (Alex, 2026-10-01: "you
      can decide").
- [x] D-40's three areas: confirmed (Alex, 2026-10-01: "Absolutely").

## R2 is closed: what waits for you (2026-09-27, `r2-close-and-readiness`)

R2's code (chunks 8 to 11) is on `main` and every R2 requirement reads `built` or names what
is left of it; nothing reads `verified` until you exercise it on the test deployment. What is
left is yours, or is a cut named below. `docs/plans/IMPLEMENTATION_STATUS.md` ("R2 close")
holds the gate results.

**Owner-blocked, before a test deploy of R2 is worth running:**
- [ ] **clamd on Railway (D-101).** "Provision clamd on Railway" just below. Until it runs, a
      deployed environment refuses every evidence file with 503 `scanner_unavailable`.
- [ ] **D-07, the model key and its EU path.** Still open from R1. R2 adds two things that wait
      on it: a bank's capped research text reaching a model (D-98), and the real agent runner
      with the worker leg that applies its events (AGT-06, H80). Until then every agent runs on
      the mock and the summary above what applies is the mock's.
- [ ] **D-09, the embedding key and the retrieval baseline.** Still open from R1; unchanged.
- [ ] **The test deployment** and **legal on standard titles.** Still open from R1; unchanged.

**Your answers of 2026-09-25 and after, as the build recorded them:**
- [x] D-98: a bank's capped research text may reach a model, a guarded second exception
      beside Ask. Built as `c11-research-requests` and `d89-agent-research` describe; nothing
      reaches a real model until D-07.
- [x] D-99: a control is a REG-05 internal item of the control kind. Built by `d89-controls`
      (OWN-05), which merged, so OWN-05 reads `built`.
- [x] D-100: the device-bound passkey policy (ID-07, ID-S16, ID-S29) is out of R2. ID-07 reads
      `pending` with "after R2 (D-100)"; its two scenarios stay skipped as a named cut, and
      banks can still require passkeys, which is all there is.
- [x] D-101: evidence arrives multipart; you provision clamd (above).
- [x] D-102: agent definitions, versions and platform agent settings are platform
      configuration, written by the console with a platform permission, step-up and audit.
- [x] D-104 (inventory search and filters) and D-105 (full CodeQL analysis on a pull request)
      are recorded in `docs/DECISIONS.md` as you gave them.

**What R2 leaves, each a named cut with the chunk that delivers it:**
- REG-06 and REG-S9, yearly attestation and waivers: chunk 13 (R3).
- CAS-04's ticket export and INT-S3: chunk 13 (R3). The actions themselves are built.
- The dated Statement of Applicability export, part of REP-02's inventory export: R3 (D-46).
  `POST /exports` answers 501 `not_built` for every kind chunk 12 builds (inventory, changes,
  cases, committee pack, audit log, configuration, tenant export); the case file, R2's one
  export, is built. The SoA itself reads on screen (REG-08).
- ACC-10 and ACC-S10, which application touches which register entry: chunk 13 (R3).
- COL-03 and COL-S4, following a record: R3.
- The `proposal_waiting` and `saved_search_hit` notifications: kinds with no producer yet
  (saved searches are chunk 13; a waiting proposal is the console's queue, no R2 chunk).
- Webhook delivery (INT-01) and comment retention (AUD-04's purge): chunks 13 and 12.
- WAT-06 and private sources: chunk 13 (R3).
- The real agent runner: waits for the D-07 EU model path (H80 before it is switched on).
- ID-07 with ID-S16 and ID-S29: out of R2 by your D-100.
- [x] **Found at the close:** no route or screen puts a team in a department. A team is added
  without one (TEN-S8 adds a team and puts people in it), and only the seed's teams carry
  a department. TEN-02 therefore stays `in_progress` with this named in its row. Default
  taken: a small follow-on package (`orgUnitId` on the team's create and edit, with its
  audit row and a journey step); nothing reads a team's department for a permission, so no
  one sees more or less than they should meanwhile. **Done 2026-09-28
  (`ten02-team-department`):** `POST /vocab/team` and `PATCH /vocab/team/{key}` (with
  `If-Match`) take `extra.orgUnitId`, an active department of the same bank (another bank's
  unit 404, a group, legal entity or deactivated department 422, null takes the team out);
  the audit rows carry it before and after; the admin's team form picks it; TEN-S8 walks it
  and TEN-02 reads `built`.
- **Also found at the close, no decision needed:** an E2E run that seeds before the bank's
  midnight and walks its journeys after it fails every date-anchored journey (H114, a test
  harness fix, **done 2026-09-28** (`r2f-h114-seeded-day`): the E2E backend now refuses to
  seed a run that would cross a bank's midnight within `E2E_RUN_MINUTES`, default 30); and Today sat at 504 to 578 ms against its 500 ms screen budget in one full
  run on this session's machine, green in the next (H115). **H115 fixed 2026-09-28
  (`r2f-h115-today-budget`):** `GET /home` asks the regulatory scope once instead of eleven
  times and counts the roadmap in one query instead of nine; under the full two-worker suite
  Today's median fell from 263 to 215 ms and `GET /home`'s from 264 to 210 ms. The budgets
  are unchanged.

**Defaults this package took:**
- An R2 row whose every scenario is un-skipped and green reads `built`, and what it does not
  cover is named in its row (AGT-06's real runner, CAS-04's tickets, COL-01's retention).
- The internal-link operations left the contract's pending list for `INPUT_DELTAS.md`: chunk
  8 built them paged and pointing at an item, on purpose.
- Coverage floors join for the R2 modules that let the wrong person through or mis-state a
  decision, measured on the close's run; no existing floor moved.
- The suite's module weights were re-measured on this session's four workers; CI deals
  modules by their relative weight, so the machine does not matter.

**Still open from the R2 packages**, each explained in its own section below (defaults taken,
nothing blocks the build): every box under the 2026-09-25 and 2026-09-27 package headings from
`x-hardening-proposals` to `r2-int-w567`. The ones that need a decision rather than a nod:
- r2-perf: the roadmap has no end without `to` (H108, medium, performance): paging it or a
  default end date as a setting.
- security-review-c11: whether raising the agents' monthly cap needs a passkey (H83); whether
  a bank may add a draft agent definition (H85); the runner leg before a real runner (H80).
- security-review-c11-access-d89: a namespace for a bank's own stable keys (H103).
- security-review-c8, -c9, -c10: the SoA unit's typed values in the audit row (H52), link rows
  that may be deleted (H64), the owner in sign-off's four eyes (H69), reviewed mail hosts in
  R2 (H78).
- c11-proposal-batches-decide: whether an agent may decide a re-tag batch row (default:
  person-only, as built).

## Provision clamd on Railway (2026-09-25, `c9-scanner-adapter`, D-101)

Evidence upload scans every file with clamd before anyone can download it. Until these steps
are done, a deployed environment refuses the first scan (`SCANNER_PROVIDER=mock` is refused on
every deployed environment, `test` included), so attaching a file answers 503 and nothing is
stored. Nothing else waits on it. Default if you say nothing: evidence files stay refused on
Railway; links and references still work.

- [ ] **Add the clamd service, in the project's EU West region.**
      1. In the Railway project, environment `test`: New, Docker Image, `clamav/clamav:stable`
         (the official image; `clamav/clamav:1.4` if you would rather pin the release). Name
         the service `clamav`, so its private host is `clamav.railway.internal`.
      2. Settings of `clamav`: region **EU West**, the same as `api` and `worker`. **No public
         networking and no domain**: clamd has no authentication and must be reachable only on
         the private network. It listens on TCP **3310**.
      3. Memory: at least **3 GiB**, 4 GiB preferred (ClamAV's own figure for loading the
         signatures). Add a volume mounted at `/var/lib/clamav` so the signature database
         survives a redeploy; freshclam inside the container updates it once a day.
      4. Variables on **both `api` and `worker`**: `SCANNER_PROVIDER=clamd`,
         `SCANNER_HOST=clamav.railway.internal`, `SCANNER_PORT=3310`. Leave
         `SCANNER_TIMEOUT_SECONDS` at its default of `60.0` unless scans of the largest file
         (25 MB) time out.
      5. Deploy `clamav` first and wait until its log shows clamd listening on 3310 (the first
         start downloads the signatures and takes a few minutes), then redeploy `api` and
         `worker`.
      6. Check: attach the EICAR test file (eicar.org) to a test case; it ends refused as
         infected, and an ordinary PDF ends downloadable.

## R2 starts: what waits for you (2026-09-25, `r2-plan-docs`)

R2 is planned and its first wave is running. `docs/plans/briefs/R2_CROSS_CUTTING.md` holds
the rules every R2 package shares. Nothing below stops the build: each question has a
default the packages take, and each answer changes a task, not an invariant already built.

**Owner questions this plan raises** (default taken in brackets):
- [x] **Tenant text to a model.** May free text a bank types (a note, an assessment, a
      comment) reach a model in a tenant agent run? (Default: no. A tenant run gets keys
      only until you answer; `R2_CROSS_CUTTING.md` (n), D-07, D-89.) **Answered (Alex, 2026-09-25): yes, guarded, as a second named exception beside Ask (D-98).**
- [x] **The control inventory.** What a bank's controls are and where their list comes from,
      for the D-89 controls work. (Default: `d89-controls` builds the shape its brief names and
      seeds nothing real.) **Answered (Alex, 2026-09-25): a REG-05 internal item of the control kind (D-99).**
- [x] **Agent-confirmed links count for My work (D-97).** A WAT-04 link an independent agent
      confirmed under D-74 now counts for "changes on your items", beside a person's
      confirmation; an unconfirmed suggestion never does. (Default: D-25 amended as D-97 says.) **Answered (Alex, 2026-09-25): default taken (D-97).**
- [x] **The re-tag batch's agent path.** Whether an agent may file a re-tag batch as well as a
      person in the console. (Default: `CHUNK11_TASKS.md` as written, the console form only.) **Answered (Alex, 2026-09-25): default taken: a person decides a batch now; the agent path is a follow-on.**
- [x] **The authenticator list source.** Where a bank's allowed authenticators (AAGUIDs) come
      from: typed in by the bank, or taken from the FIDO metadata service. (Default:
      `CHUNK11_TASKS.md`'s sign-in policy, a list the bank types.) **Answered (Alex, 2026-09-25): not in R2; the device-bound policy moves out and banks can still require passkeys (D-100).**
- [x] **TEN-04 moves to chunk 10 (D-95).** Out-of-office with a delegate is built beside the
      reminders, escalation and delegation that read it. (Default: chunk 10; say the word and it
      goes back to chunk 8's cuttable list.) **Answered (Alex, 2026-09-25): default taken (D-95).**
- [x] **When a banking group's scope is built (D-69, D-96).** (Default: as
      `r2-banking-groups-brief` sets it in D-96.) **Answered (Alex, 2026-09-25): default taken (D-96).**
- [x] **Search scope in R2 (D-10).** D-10 kept tenant content out of search in R1 and put the
      question at R2. (Default: still library only; no tenant text is embedded.) **Answered (Alex, 2026-09-25): default taken: library only through R2 (D-10).**
- [x] **ADM-02's languages (D-94).** Which content languages the console's jurisdiction and
      translation surfaces carry. (Default: as `x-jurisdictions-by-proposal` sets it in D-94.) **Answered (Alex, 2026-09-25): default taken (D-94).** Languages stay a read-only seeded list; jurisdictions are relabelled, retired and restored by proposal.
- [x] **Evidence upload and the scanner.** That evidence arrives by multipart through the API
      rather than a presigned PUT (`CHUNK9_TASKS.md` ruling 4), and that the R2 deploy needs a
      `clamd` service (`PARALLEL_PLAN.md` §7.3). (Default: multipart; a deployed environment
      with no scanner refuses to store a file.) **Answered (Alex, 2026-09-25): multipart confirmed (D-101). Provisioning clamd is your own action, below.**
- [x] **PRD 0.7's OWN group (D-91).** Confirm the ownership requirements as `r2-spec-d89`
      writes them into the PRD. (Default: as D-91 and ADR 0059 say.) **Answered (Alex, 2026-09-25): default taken (D-91), with D-98 and D-99.**

**Your own action:**
- [ ] **Provision `clamd` in Railway EU West (D-101).** Until it runs, a deployed environment
      refuses every evidence file with 503 `scanner_unavailable`.

**Non-blocking defaults already taken**, each in the brief that holds it:
- Chunk 9's four (the evidence allow-list and 25 MB cap, every `cases.read` holder downloads,
  sub-statuses without a route, the scanner refusal at first use): `CHUNK9_TASKS.md`,
  "Not questions". q-case-close is answered, Option B (D-92).
- Chunk 10's: `CHUNK10_TASKS.md`, "DEFAULTS TAKEN" and "Open questions"; `c10-close` copies
  them here.
- Chunk 11's, plus every plan limit as a setting until plans exist: `CHUNK11_TASKS.md`,
  "Defaults taken"; `c11-chunk-close` copies them here.
- Agent access's: `docs/plans/briefs/AGENT_ACCESS.md` and the D-73, D-76 and D-77 items in
  "Landed from `origin/claude/r1-integration`" below.

**CLAUDE.md edits only you make:**
- [ ] Sections 3 and 5: the agent access text already listed under "Landed from
      `origin/claude/r1-integration`" (a) below.
- [ ] Section 11: the golden paths are J-1 to J-12 as `@smoke`, per PRD section 5; the file
      still says J-1 to J-8. (The PRD on `main` stops at J-11; J-12 arrives with PRD 0.7 from
      `r2-spec-d89`.) The journey titles for J-9 (HOM-S13), J-10 (REG-S16) and J-11
      (ACC-S13) already carry `@smoke`.

## `r2-banking-groups-brief`: a banking group's scope per legal entity (2026-09-25)

The planning pass D-69 asked for is written: `docs/plans/briefs/BANKING_GROUPS.md`. Nothing
is built. D-96 records the schedule, the build after R2, which you took as the plan's default
on 2026-09-25; the item "When a banking group's scope is built" above and the 2026-09-22
item "A banking group with several regulated companies" below are answered by it.

**Your call** (default taken in brackets):
- [ ] **Promote the build into R2?** (Default: no, after R2. Section 12 of the brief lists its
      packages; it needs chunk 8 done, and chunk 11 for agent access.)
- [ ] **A read wall between entities.** Should a member scoped to one company be unable to
      read another company's register rows, gaps and evidence (an insurer kept apart from its
      bank sister, say)? (Default: no wall. A member's entity scope narrows where their
      permissions act and sets their default view; any member reads any entity, as D-21
      treats a department. A wall later adds a filter, not a column.)
- [ ] **"Whole group" in the switcher for everyone.** (Default: yes, because reads are not
      walled. It goes if the wall comes.)

**Chunk 8 rows, so the build stays additive** (the brief's section 11; each is chunk 8's own
correctness too, and none needs you unless you disagree):
- [ ] **(a) `c8-reg-applicability`:** the span ("which entities an obligation spans") is one
      named function that also exposes the entity's terms as a dimension map, and every
      reader of the span calls it.
- [ ] **(b) `c8-ten-organisation`:** `PATCH /tenant/org-units/{id}` refuses changing `kind`
      to or from `legal_entity` while a licence, a per-entity scope row, a gap or a duty
      occurrence names the unit (409).
- [ ] **(c) The writers of `TenantObligationScope`, `Gap.org_unit` and
      `DutyOccurrence.org_unit`** (`c8-reg-applicability`, `c8-reg-status`,
      `c8-reg-gaps-risk`, `c8-duty-occurrences`) check that the unit is an active legal
      entity (422 `not_a_legal_entity`), with a test each.

**Not a question:** a narrowing is a footprint change, so it keeps FP-02's request, second
person and passkey, both ways (CLAUDE.md section 5, D-89). The brief says so to stop a
lighter gate being proposed for entities.

## R1 is closed: what waits for you (2026-09-24, `r1-close-and-readiness`)

R1's code is on `main` and its gates are green; what is left is yours. The four that block
the first real test, then every open box a package added on 2026-09-23 and 2026-09-24.

**Owner-blocked, before a test deploy is worth running:**
- [ ] **D-07, the model key.** An Anthropic API key for the test environment, plus the cost of
      a run and your approval that a reader's typed Ask question may reach that endpoint there
      (`k-anthropic`). Until then Ask, the "So what?" draft and the confirming agent run on the
      mock, and the real-model timings of NFR-02 are not measured.
- [ ] **D-09, the embedding key and the retrieval baseline.** An API key for the first
      embedding model. The retrieval track of the release gate (SRC-05) is wired and
      **unrecorded**: a retrieval regression does not fail CI until the baseline is recorded
      with that key (`c7-embedder-selection-baseline`). Search runs by keyword and mock vectors
      until then.
- [ ] **The test deployment.** The Railway project, the test host and `WEBAUTHN_RP_ID`, the
      EU mail sender and `TRUSTED_PROXY_HOPS` ("Before the first test deploy" below). Every R1
      requirement reads `built`; none reads `verified` until you exercise it there.
- [ ] **Legal on standard titles.** "Legal, before any standard is seeded" below: what the
      publishers' terms allow. ISO/IEC 27001 exists for tests and E2E only until you answer.

**Security, the one medium finding still open:**
- [x] **H33: must two agents' keys come from two people?** Answered 2026-09-24 in chat:
      "Current state is fine". H33 is a cut you accepted (D-89): independence is checked by
      definition and key, platform admins are trusted, and the audit trail names who minted
      each key.

**Every open box added on 2026-09-23 and 2026-09-24**, each explained in its own section below:
- security-review-c4: console tenant creation takes no step-up.
- lib-instrument-card-fixes: the lineage headings' wording.
- vocab-term-provenance: the risk that comes with D-79's lift.
- proposals-reads-agent-visible: which version an open proposal is compared with.
- agent-flow-run-guards: an agent's key must name an open run of its own; finding similar records names no run.
- agents-confirmer-definition: the confirming agent's self-reported metadata; `library-confirmer` ships with no labelled evaluation case (v2 stays a draft until its evaluation rows exist); an open proposal's reason is kept nowhere; `AgentDecision` on the approve and reject bodies; whether a bank reads the confirming agent's reasoning.
- agents-sector-scope-eval: the two AGT-08 tolerances.
- search-eval-gate: the unrecorded retrieval track (the D-09 item above).
- tax-jurisdiction-derivation: where a record's derived jurisdictions show.
- search-ask-backend: Ask sends a reader's question to the model.
- i18n-en-sv-switch: how a person picks their interface language.
- api-docs-identity-auth: the passkey prompt's two-minute limit; re-enrolment signs out in one bank only.
- watch-curation-confirm-backend: a person's confirmation needs a fresh passkey; both agent names on a machine-confirmed fact; a library editor's own filing is a suggestion; nobody confirms their own filing.
- tax-nordic-seed: Folketinget as an authority.
- lib-standard-e2e-seed: the default taken until the legal answer; the national-adoptions note.
- ai-log-read: a library "So what?" shows the reading bank's own review.
- proposals-kind-instrument-obligation: no citation table; approval does not stamp "last verified"; `update_obligation` and `retire_record` not built; an agent's approval of a new record; a new instrument in the bank's library updates.
- watch-regime-required: a run's classification as AI output; every change names a regime and a merge is exempt.
- ask-screen: an answer the model stopped at its length limit.
- std-journeys: `seed_e2e` and the standard (D-85).
- watch-standards: which publishers no run reads; ISO/IEC 27001 seeded active on a new database only; `licensed_text` has nothing to refuse.
- ask-standard-no-answer: Ask answers nothing about a standard.
- r1-int-w23: the evaluation set's own library door and the merge approval's watch door (D-87).
- security-review-c7: may a bank's search text reach the embedder and the reranker.
- r1-close-and-readiness (the end of this file): chunk 6's three confirmations and chunk 7's two.

## Before the first test deploy
- [x] `docs/inputs/schema.sql` and `docs/inputs/data-model.md` (version 0.3) landed on 2026-09-19 at 09:38 together with the updated `INPUT_DELTAS.md`. Chunk 1 starts from them.
- [ ] Create the Railway project in EU West: Postgres with pgvector, Redis, a private bucket, services `api`, `worker`, `beat`, `web`. See `docs/runbooks/RAILWAY_DEPLOY.md`.
- [ ] Point a test host at the web service (for example `app.bleqq.com`) and set `WEBAUTHN_RP_ID` to it. Passkeys made on a `*.up.railway.app` host stop working the day the host changes.
- [ ] A transactional email sender on an EU region for invitation codes, with SPF and DKIM on the sending domain.
- [ ] D-09: an API key for the first embedding model to try. Until then the test deploy searches by keyword only.
- [ ] D-07: an Anthropic API key for the test environment.
- [ ] `TRUSTED_PROXY_HOPS` (security review F1, `docs/security/CHUNK1_AUTH_REVIEW_2026-09-19.md`): since review 2026-11-11 L-18 a deployed environment defaults to `1` and refuses `0` at boot, so there is nothing to set; leave it unset, or remove an explicit `0`. Railway's edge writes `X-Forwarded-For` (source: Railway's help station, not official docs); confirm on the test deploy that the security log shows your own address, not the proxy's, then mark the Verification_Log row verified.

## security-review-c4 (chunk 4 security review, 2026-09-23)
- [x] **Must two agents' keys come from two people?** Answered by Alex in chat on 2026-09-24: "Current state is fine" (D-89); H33 is an accepted cut. Found as M5 (`docs/security/CHUNK4_REVIEW_2026-09-23.md`). Since D-14's answer an independent agent is the library's whole second pair of eyes, and today one platform admin can mint the proposing key and the reviewing key and so alone push a change into the library. Default proposed, not built (H33): a `proposals:review` key only for an active agent of kind `review`, never beside `proposals:write`, and a key decision refused when the same person minted both keys or proposed the change. Say yes, or say that one admin minting both keys is acceptable.
- [x] **May an independent agent approve a brand-new record?** Settled on main before this review merged (wave 4 integration, 2026-09-24): D-79 opens `new_instrument` and `new_obligation` to an agent, because both records carry `verified_origin` and `verified_by_agent`, and keeps `new_provision` and `new_provision_version` for a person, because a provision and its versions have no column to name a confirming agent. Both provision kinds are pinned refused to an agent by a test (`tests_kinds.NewProvision`). Confirmed by Alex in chat on 2026-09-24 (D-89): "an agent can always add things to the library, and then another agent can verify it".
- [ ] **Console tenant creation takes no step-up** (T7, playbook 4.2), while CLAUDE.md section 5 puts role changes behind one, and this call hands an administrator role to an outside address. Default kept: no step-up. Say if it should ask for one.

## Found by the cold-start journey (2026-09-20)
- [ ] `bootstrap_platform` prints the one-time enrolment link to the shell as well as emailing it, and `FIRST_RUN_SETUP.md` said it "prints nothing secret". The runbook now says what it is and warns you to close the shell afterwards, and the cold-start journey reads the printed link, which is how it can enrol the first admin before any mail sender is proven. Decide whether the deployed command should keep printing it: dropping the line would make step 4 depend on a working mail sender on the first day, and the journey would read the mock outbox instead.
- [x] A brand-new bank's Watch tab answered "Not found" before chunk 5. **Corrected in the review of `645b1c3..2492f80`:** `/watch` has its route now, with the feed's own empty state, as Roadmap and Search have theirs, so a first-run demo no longer shows it. Nothing for you here; the cold-start journey's watch step is still a `test.fixme` naming chunk 5 and is engineering's to turn on.

## Before any real user enrols
- [ ] Confirm who adds a library flag in journey J-5. The PRD's journey says "Admin adds a flag", but a flag is a library vocabulary, so adding one is a proposal (VOC-07), and the PRD's permission table (section 6) gives `proposals.create` only to the compliance officer. The build follows the table: the compliance officer proposes, a library editor approves. If the tenant admin should propose too, say so and the admin role gains `proposals.create`.
- [ ] Confirm the passkey name list may be used. New passkeys are named from the community AAGUID list (github.com/passkeydeveloper/passkey-authenticator-aaguids, `aaguid.json` at commit `91caa53`, names only, vendored in `backend/apps/identity/data/passkey_aaguid_names.tsv`). The repository publishes no licence; its README limits use to naming passkeys in a person's own passkey list, which is exactly our use. If you would rather not rely on an unlicensed list, deleting that file is safe: passkeys then fall back to names like "Chrome on Windows" and "Security key".
- [ ] D-05: the brand layer ships placeholders (`frontend/src/styles/brand.css`, values from `design/brand/README.md`). One note from Phase 0: every dark-theme brand value is also replaced (the brief forbade any SEB value surviving). Confirm or replace it when you pick the final values. (The earlier dark negative pill workaround is gone: in dark the four status pills now use Green's own `-03` background, lowest 5.40:1, per `design/system/pills-and-labels.md`.)
- [ ] D-02: confirm the production host and RP ID.
- [ ] Playbook 6.4 lists button labels under the `microlabel` role (uppercase); the foundations amendment of ADR 0020 sets them in `body` at 500, sentence case, as shadcn does, and the app now follows the design. Confirm, or say so and buttons go back to microlabel.
- [ ] D-05: choose our own brand green and sand, and clear the use of Green with SEB given your role there.
- [x] D-14: name the first library editors. **Answered 2026-09-20 (item 19):** nobody. bleqq staffs no editorial function; an independent agent gives the second pair of eyes and the `library_editor` role stays unstaffed, for the proposals you take over yourself (D-62, ADR 0054).
- [ ] Security review F9 (medium): default taken on 2026-09-19 without waiting: adding or removing a passkey from a full session is allowed only while the session is younger than the step-up window or with a fresh step-up assertion; a sign-in or enrolment no longer counts as a step-up, so every step-up action asks for the passkey explicitly (ID-S14). Revert only if you want passkey management without a second prompt later in a session; the reasoning is in `docs/security/CHUNK1_AUTH_REVIEW_2026-09-19.md`.
- [ ] Security review F12 (medium): default taken on 2026-09-19: the enrolment code and invitation mails are sent by the worker after commit, so the neutral and sending paths take the same time. Nothing to decide unless you prefer synchronous mail on the test deploy.
- [x] Tab bar, open question 1 (`design/system/navigation.md`): answered 2026-10-03. A rounder, modern bar but not a capsule: 20 px bar, 16 px current tab filled with the neutral primary, solid icon on the current tab.
- [ ] Tab bar, open question 2 (default taken on 2026-09-19): the More sheet closes on a choice, Close, Escape, a tap on the scrim or a route change, not by swiping it down. Swipe to close would need vaul, whose repository says it is unmaintained, or Base UI's Drawer, a second headless library beside Radix.
- [ ] Tab bar, open question 3 (default taken on 2026-09-19): the rail starts at 1024 px, so the 13-inch iPads in portrait (1024 and 1032 px wide) get the rail, with 784 px of content beside it. Say so if they should get the tab bar; that needs a switch point above 1032 px, which is a step in neither Green nor Tailwind.
- [ ] Tab bar, open question 4 (default taken on 2026-09-19): every tab links to its section's root, as the rail does. Apple keeps each tab's place when a person switches tabs; that memory is not built.
- [ ] Tab bar, open question 5 (default taken on 2026-09-19): the rail's current row keeps its approved treatment, the neutral tint and medium weight. The current tab and the current row in the More sheet add a 1 px outline, because the tint alone measures 1.19:1 against the bar and fails WCAG 1.4.11. Say so if the rail's current row should gain the outline too.
- [ ] `<html lang>` is the build default (`NEXT_PUBLIC_DEFAULT_LOCALE`), while signed-in screens render in the person's own language. The tab bar sets `lang` on its own `nav` so its labels hyphenate and are read out in the right language. Confirm that `<html lang>` should follow the person's language, so the whole page does the same.
- [ ] Navigation checks on a real iPhone, in Safari and as a home-screen app (`design/system/navigation.md` section 18): the tab bar clears the home indicator in portrait and landscape, and landscape shows the inline bar; the page gutter clears the notch in landscape; with a hardware keyboard, the focused skip link clears the notch in landscape; Safari's toolbar tint does not pick up the bar; the keyboard hides the bar and brings it back.
- [ ] Navigation checks on a real Android phone in Chrome: with gesture navigation the tab bar clears the gesture area; the keyboard hides and restores the bar; the back gesture with More open closes the sheet along with the page.
- [ ] Navigation checks on a real iPad: portrait with and without a hardware keyboard; rotating with More open, and with the rail's account menu open, leaves nothing stuck; the rail footer clears the home indicator in landscape.
- [ ] Swedish tab labels on a real phone (E2E runs in English only): at 360 px every label fits on one line; at 320 px "Bevakning" breaks at a hyphen.
- [ ] Windows forced colours on a desktop zoomed below 1024 CSS px: the current tab shows its outline (forced colours alone draw one since 2026-10-03).
- [ ] Regulatory scope, the Swedish name (default taken on 2026-09-19): the section under Admin that decides what every member sees is called **Regulatory scope**, in Swedish **Regulatorisk omfattning**, with the short forms "I vår omfattning", "Inte i vår omfattning" and "Visa utanför vår omfattning" on the list screens. Confirm the Swedish wording, or give the words you want and the message catalogs follow. Every string is in `docs/plans/briefs/REGULATORY_SCOPE.md` section 2.
- [ ] Regulatory scope, firm types and regimes: on 2026-09-19 you asked whether "Kort" belongs. It does, as two licensed activities (card issuing, card acquiring) under Payments, and the missing payment-sector permit types become legal entity types (payment institution, e-money institution, credit market company, investment firm), all verified against FI's register before seeding (REGULATORY_SCOPE.md T01). Still open, default none: a Funds regime, occupational pension company as an entity type, and relabelling "AI and ICT" to "ICT risk and AI".
- [ ] Regulatory scope, open question on a reason for each change request (default taken on 2026-09-19: not added): FP-02 does not ask for one, and four eyes, the passkey step-up and the per-term audit rows already record who changed what. If you want one, it is a column on `footprint_change_request`, required in both the API and the UI.
- [ ] Regulatory scope, open question on an admin's second identity (default taken on 2026-09-19: no code): one admin can invite a second identity they control, or grant `footprint.approve` to a new member, and then approve their own request. The check constraint cannot see this; the audit log shows the invitation or the role grant next to the approval. The alternative is refusing the approval with 409 `four_eyes_violation` when the approver's membership, or the role grant that gives them `footprint.approve`, is newer than the request. Say which you want.
- [ ] Regulatory scope, open question on Admin holding both permissions (default taken on 2026-09-19: keep it): PRD section 6 gives Admin both `footprint.request` and `footprint.approve`, so two tenant admins can change the scope with no compliance officer involved. Keep it, or narrow it in a PRD revision?

## PRD 0.3, decided by default on 2026-09-19

PRD 0.3 landed the three things you asked for in chat: My work and participants,
markets, and standards within the sector scope. The wording of the bump is
yours; everything under it is a `docs/DECISIONS.md` row (D-18 to D-47) with an
ADR (0026 to 0041), each reversible. These are the ones that need you.

- [ ] Read PRD 0.3 itself: the sharpened sector-scope paragraph, the standards
      paragraph, FP-04, HOM-05, COL-04, INV-08, WAT-07, AGT-08, REG-08, the
      amended FP-01, INV-01, INV-02, WAT-03, TEN-02, TEN-03, CAS-03, COL-01,
      COL-02, AGT-04, REG-01, HOM-03, REP-02 and ADM-01, the six new acceptance
      criteria, and the journeys J-9 and J-10. Say the word and any row goes
      back; nothing is built on them yet.
- [x] **Private notes (D-22).** Answered YES on 2026-09-19: no private notes, the
      recommendation as written (D-60). ADR 0028 moves to accepted; the original
      question is kept below for the record. The default is
      shared comments in a panel called "Comments and mentions", because every
      role holds `audit.read`, every write stores before and after values, and
      the outbox feeds webhooks and the audit stream, so nothing written the
      ordinary way is private. Real private notes would change a product
      invariant: a per-user row-level policy, audit and outbox rows without the
      text, exclusion from exports, and compliance work hidden from the tenant's
      own auditors.
- [x] **Aspiring markets outside EU, SE, DK, NO and FI (D-33).** Which ones do
      you have in mind, and in which release? Each is a change to the platform's
      scope, not a tenant setting: it needs a jurisdiction row, its authorities,
      its sources and a content language before a sweep can find anything.
      Until then a Swedish bank can watch only Denmark, Norway or Finland.
      **Answered (Alex, 2026-11-14): all of SEB's home markets.** D-145 and ADR
      0070 add Estonia, Latvia, Lithuania, Germany, the United Kingdom, the
      Netherlands, Austria and Switzerland ("Every home market" at the top).
- [ ] **The sector vocabulary, answered once (D-40).** The default names tax and
      AI in the PRD's scope sentence, maps the PRD's six sectors onto terms of
      the existing `licensed_activity` dimension by proposal, and adds a regime
      term only when an instrument needs one. Tell us whether sustainable-finance
      disclosure, consumer credit and the Accessibility Act as applied to banking
      are in scope. This is the same question the regulatory scope spec asks
      about firm types, so one answer settles both.
- [ ] **The standards seed list (D-47).** The default seeds ISO/IEC 27001:2022
      only, once its facts are fetched, with no lineage rows. Decide on ISO
      22301, ISO/IEC 27701, PCI DSS, the Swift CSCF and ISO/IEC 42001, and
      whether ISAE 3402 or SOC reports a tenant issues to its own clients are in
      scope at all.
- [ ] **A Statement of Applicability export in chunk 8 (D-46).** The default
      keeps the dated export in R3 and uses the filtered register as the SoA in
      R2. Banks need the document at a certification audit, so say if you want a
      CSV pulled forward.
- [ ] **A content licence (D-35).** The default is that the shared library holds
      a standard's public facts and one conformance duty in our own words, never
      its clause or control titles. Pursuing a licence (from a national member
      body or the publisher directly) would let the library hold more. Until you
      say so, it stays facts only.
- [ ] Design cards still to be drawn before their chunks: the "Standard" pill's
      wording and tone; the regulatory scope page's opt-in group with "None
      followed"; the "Markets we watch" panel; My work; the participants panels;
      the entity screen's "Licences and certificates"; and a standard
      instrument's empty provision tree. (c8-cards-register, 2026-09-25: the units
      list, the paste dialog and the Statement of Applicability view are drawn in
      `design/screens/tenant-obligation-units.html`; the decide-selected queue is
      struck, because D-75 leaves nothing to decide in bulk.)

### Legal, before any standard is seeded

`f03-T34` fetched these facts on 2026-09-19 and logged them in
`docs/plans/Verification_Log.md`, section "PRD 0.3 standards facts". The
questions below are still yours: they ask what the terms **allow us to do**,
which no page answers. ISO's own terms could not be read at all (every
`www.iso.org` URL answers HTTP 403), so the ECLA claims in the standards
analysis stay unverified.

The strictest terms we did read: SFS forbids developing or training AI with the
content of standards; IEC and PCI SSC forbid derivative works; Standard Norge
needs a paid reproduction agreement for any excerpt. All of them are consistent
with D-35, which keeps clause and control text out of the library.

- [ ] May the library store and show a standard edition's official title and our
      one-sentence conformance duty?
- [ ] Does automated monitoring of a publisher's catalogue page, keeping a URL, a
      date and a content hash and no snapshot, respect its site terms and its
      text-and-data-mining reservation? Which publishers may be read
      automatically? The default reads none until you say so, so a revision opens
      no case until one is cleared.
- [ ] Before the first bank uses units: is a bank's list of clause and control
      references with its own titles, held in our service, "internal reference"
      or "integration into a compliance system", for the bank and for us? Is a
      person's paraphrase a derivative work? Does a support-access grant (TEN-06)
      to unit text count as disclosure? If the answer is no, chunk 8 ships
      without the unit table and the conformance row per entity still works.
- [ ] What the payment-card and messaging-scheme terms allow, and what the Nordic
      member-body licences cover.
- [ ] Terms of service: a clause making each tenant responsible for its own
      standards licences and for any licensed material it uploads as evidence,
      plus a takedown process.

### Outside facts: fetched, and the five that no site would give us

`f03-T34` fetched every fact of `STANDARDS.md` section 9 on 2026-09-19 and wrote
them into `docs/plans/Verification_Log.md` with their URLs. The ISO/IEC 27001
edition and amendment, the Annex A rule, the IAF MD 26 transition dates, the
Nordic adoptions, the PCI DSS version and its retirement practice, and the terms
of IEC, PCI SSC, SIS, DS, Standard Norge, SFS and Global ACI are all verified
there. Five are logged as **not verified**, each with its reason, and each one
needs a person or a different route:

- [ ] **ISO's licence terms and its text-and-data-mining reservation.** Every
      `www.iso.org` URL answers HTTP 403, `robots.txt` included. Someone has to
      read the ECLA and the site terms in a browser.
- [ ] **ISO's systematic review cycle.** Same 403; `www.iec.ch` too. Nothing in
      the product may schedule a review from an assumed cycle until this is read.
- [ ] **The ISO stage code and the ISO catalogue page.** Same 403. The IEC
      webstore serves the joint ISO/IEC catalogue instead, but gives a status
      word, not a stage code, and offers no feed of any kind.
- [ ] **ISO/IEC 17021-1's certification cycle.** Paid text. The three-year cycle
      is logged from IAF MD 5, which governs QMS, EMS and OH&SMS, not ISMS.
- [ ] **The Swift CSCF version and attestation window.** Every `swift.com` and
      `www2.swift.com` URL answers HTTP 403. The Swift CSCF stays out of the seed.

One fact worth knowing before the seed is written: **IAF no longer exists.**
Global ACI took over the roles of IAF and ILAC on 1 January 2026, and IAF's
mandatory documents stay valid only until equivalent Global ACI documents are
adopted. The ISO/IEC 27001:2022 transition MD 26 describes ended on
31 October 2025.
- [ ] Agent definitions are read at seed time by a small reader in `backend/apps/agents/seeds/definition.py` instead of PyYAML, because PyYAML is a development dependency, the image installs `--only main`, and `seed_reference` runs on every deploy; changing dependencies was outside the package. It reads the five scalar fields the `agent` row needs and refuses anything else, and a test parses the same file with PyYAML and demands the two agree. Say the word and PyYAML moves to the main dependencies, after which the reader is deleted and the seed loads the whole definition — which is what chunk 11 needs anyway, when tools, budgets and vocabularies become columns.

## Before the first bank tenant
- [ ] D-07: contract an EU-pinned inference path.
- [ ] D-15: switch to `staging` and `main` with a second reviewer.
- [ ] Independent penetration test. Certification path (ISO 27001 or SOC 2).
- [ ] DPA, master agreement with the DORA Article 30 provisions, subprocessor list, insurance.
- [ ] Sentry on its EU region, or decide against it.
- [ ] The design for the screens the prototype lacks (`design/README.md`), if you want to shape them before the agent does.
- [ ] Overlay motion (tab bar open question 6): `Modal` and the More sheet open and close without animation, so the two stay consistent. Say if you want motion, and it is added to both together.
- [ ] Dark-theme screenshots of the tab bar and the More sheet. The app already follows the system's dark setting (next-themes puts `dark` on `<html>`; there is no switch in the app), so they can be taken now. Until you ask for them, `contrast.test.ts` pins the dark values and the NFR-S9 journey measures them in a browser under a dark system theme.

## PRD 0.4, from your answers of 2026-09-19

- [ ] Read PRD 0.4 itself: the version row, ID-02 and ID-12 (SSO), INV-07,
      PRO-03 and AUD-03 (private records and problem reports), WAT-01 and
      WAT-06, AGT-03, AGT-04 and AGT-05 (whose agents a bank changes), AUD-04
      (retention), REP-04 (tenant exit), ADM-02 (the console loses its
      problem-report surface) and the one new permission,
      `private_records.approve`. Say the word and any row goes back; nothing is
      built on them yet.

## Decisions the parallel build waits on — all answered (2026-09-20)

You answered all twelve on 2026-09-19, and added a thirteenth of your own about
whose agents a bank may change. Nothing in the parallel plan waits on a decision
any more. What each answer means is a row in `docs/DECISIONS.md` (D-48 to D-61)
with an ADR (0042 to 0053), the researched detail is in
`docs/plans/briefs/OWNER_RECOMMENDATIONS.md`, and everything the answers changed
is listed in `docs/plans/briefs/PRD_0_4_CONSOLIDATION.md`. PRD 0.4 carries the
five that change the product: support access, private records, SSO, retention
and tenant exit, plus problem reports and the agents.

- [x] q-urgency (D-48), q-support-access (D-49), q-search-fence (D-51),
      q-feed-token (D-52), q-eu-guards (D-54), q-credential (D-55), q-exit
      (D-56), q-private (D-57), q-sso (D-58), q-platform-counters (D-59) and
      q-private-notes (D-60): the recommendation as written.
- [x] q-Q1 (D-50): your answer replaced it. A problem report stays in the bank,
      and the watch agents re-check the library on every run and propose the
      correction.
- [x] q-retention (D-53): your answer replaced it. Ten years after a record's
      last use, one period for every bank.
- [x] The agents question you raised yourself (D-61): bleqq's agents are the
      base package and no bank changes them; the tenant controls are for the
      agents a bank adds for itself.

The table below is the record of what each question blocked while it was open. Every row is answered now and none of them blocks anything. "Needed by" counted hours from the plan's start on 2026-09-19 evening. The main agent's recommendation for the first four is in the chat of 2026-09-19.

| Key | Question | Blocks | Needed by | If late |
|---|---|---|---|---|
| q-urgency | Is urgency's tone fixed by its ordinal? Option A: the rows are fixed, create is refused, and only labels and SLA days can be edited. Option B: an editor may add a level and pick its tone, which lets a person choose a pill tone. This is chunk 3's NFR-S10 question | `c3-urgency-rule`, and through `c5-fe-watch-data-layer` every watch and case screen that shows urgency; NFR-S10's status | hour 1.4 | NFR-S10 stays in progress. The watch screens wait from about hour 8, and R1 moves with them |
| q-Q1 | **Answered 2026-09-19.** How may platform staff read and resolve tenants' problem reports? They may not: a bank's reports stay inside the bank, and the watch agents find library deviations themselves | nothing waits: `c4-report-window` is gone and the chunk 4 report packages are replanned for the answer (PARALLEL_PLAN section 3.3.1). AUD-03 is built in that shape | — | — |
| q-search-fence | Is `search_chunk` a LibraryModel, with `search/indexing.py` on the library-fence allowlist, or a derived model with its own write guard? H7 applies either way: the index carries the owner and its own row-level security | `c7-search-index`, and through it hybrid search, `POST /search/similar`, Ask, J-7 and R1 | hour 6 | Chunk 7 has about an hour of slack. After that, each hour late moves R1 by about an hour. Ruling 4's fallback unblocks chunk 5, not chunk 7 |
| q-feed-token | The calendar feed token sits in the feed URL, so the hosting edge's logs hold it. That is the class of problem fixed for invitation tokens (F29, e604de7). Accept it with rotation, or change the design? | `c6-upcoming-calendar-backend`, `c6-calendar-feeds-screen` | hour 11 | Chunk 6 cannot close, and R1 waits |
| q-support-access | Who grants support access? TEN-S6 says a tenant admin, while PRD section 6 gives `support_access.grant` to the platform admin. Is it read-only in R2? How does the console name the tenant? | `c8-card-people-access`, `c8-ten-support-grants`, `c8-support-access-mechanism`, `c8-ui-support-access`, `c10-j8-extension` | hour 4 | Those packages wait, and chunk 8 closes with TEN-06 named open |
| q-retention | Is retention set per tenant for cases, evidence and audit (AUD-04), and how does a purge treat append-only tables? The earlier default purged notifications only, which cuts AUD-04 | `c12-retention-contract`, `c12-retention-purge`, `c12-fe-data-retention`, `c12-config-policies` | hour 22 | Those packages wait, and chunk 12 closes with AUD-04 open |
| q-eu-guards | Which processing locations outside the EU should the production boot refuse? | `c14-eu-data-location` | hour 27 | That package waits |
| q-credential | Does a stricter credential policy apply at sign-in, so existing synced passkeys stop working, or only when a passkey is registered? | `c11-credential-policy` | hour 28 | Chunk 11 closes with the credential policy named open |
| q-exit | Does tenant deletion need four eyes as well as step-up? May deletion remove append-only audit rows, or are they kept, and on what GDPR basis for the names in them? | `c12-exit-deletion`, and through it `c12-exit-export` and `c12-fe-data-exit` | hour 28 | Tenant exit waits, and chunk 12 closes with it open |
| q-private | Who approves tenant-private instruments and obligations (a PRD section 6 bump)? May private text reach a model or the embedder? May a private source start without review? | `c13-private-*`, their screens and `c13-e2e-private` | hour 33 | WAT-06 and INV-07 are cut and named |
| q-sso | How does SSO sit beside "a passkey is the only way in"? Does SSO replace the enrolment code? May a member with a passkey sign in by SSO? What does `enforce_sso` mean? | `c13-sso-*`, `c13-scim`, `c13-fe-sso`, `c13-e2e-identity-admin` | hour 34 | ID-12 is cut from R3 and named |
| q-platform-counters | May the console show per-tenant stream lag, failed jobs and usage through a narrow audited read? Or does each tenant alone see its figures? | `c14-billing-usage`, `c14-health-backend` | hour 38 | Tenant-only figures, and the console shows platform rows only |

## Open details from those answers

Nothing is blocked: each has a default the build uses, stated below. Say the
word and any of them changes.

- [ ] **What counts as "use" for retention, and whether the ten years can move
      (D-53).** The default: the latest of closure, removal, a change, or a
      reference from a live record, and a read never counts; and one fixed
      period that a bank cannot change. Needed before `c12-retention-contract`
      starts, because every tenant table must say what its "last use" is.
- [ ] **Whether bleqq's own editors may read problem reports (D-50).** We read
      "in the bank only" as covering bleqq too, so no editor, agent or model
      reads a report and the console has no problem-report surface. If you meant
      that bleqq may read them, say so before chunk 4's tail is rebuilt.

## Questions your two decisions of 2026-09-19 raise (problem reports, agents)

Nothing waits for these: the replan of 2026-09-20 took a default for each and says so in
`docs/plans/briefs/CHUNK4_TASKS.md` and `docs/plans/PARALLEL_PLAN.md` section 3.3.1.
Change any of them and the answer changes a task, not an invariant.

**Problem reports (your item 3)**

- [ ] **Should a bank's compliance officers see each other's reports?** Default: **yes**,
      under one permission. A holder of `proposals.create` (the compliance officer today)
      lists and closes every report of their own bank; every other member sees and closes
      only their own, under `problems.report`, which everyone holds. That adds no
      permission and leaves PRD section 6's matrix alone, as D-19 did for participants. A
      dedicated `problems.manage` would be a PRD section 6 bump; say the word.
- [ ] **Should `problem_report.tenant` become NOT NULL?** Default: **no, leave it
      nullable for now.** Since your item 3 no report belongs to the library, so a row
      with no tenant is dead shape — and under the mixed policy it would be readable by
      every bank. The writer already refuses one (`create_report` takes a tenant, not an
      optional one) and the route cannot reach it, so nothing can write one today. Making
      the column itself NOT NULL means taking `problem_report` out of the five mixed
      tables named in `docs/CONVENTIONS.md` section 11 and in `MIXED_TABLES` in
      `backend/apps/shared/tests_rls.py`, replacing its policies and rewriting the guards
      that build and probe a tenant-less row. That is a change to the two-zone contract,
      so it waits for you. No data migration is involved: nothing has ever written a row.
- [ ] **How does a report close?** Default: the reporter or a permitted colleague sets
      `answered`, `fixed` or `rejected` with a required note, using the kinds chunk 3
      already wrote. No close-reason vocabulary is added.
- [ ] **Does the reporter get a notification when their report is closed?** Default: no.
      They see the state on the record; My work lists no problem reports.
      Notifications are chunk 10, and adding one there is small.
- [x] **PRD wording.** Done in PRD 0.4: AUD-03 now reads "A problem report stays inside
      the bank that filed it", ADM-02 lists no problem-report surface, and AUD-S5 and
      ADM-S4 in `backend/apps/governance/app.md` follow.
- [ ] **Where does a bank see that a library record it doubted was corrected?** Default:
      Library updates, like any other library change. The watch agents' re-check (chunk 5)
      produces an ordinary proposal, which carries no bank's words.

**Agents (your item 14)**

- [ ] **A bank's research request with no agent of its own.** Default: refused, because a
      bank cannot command bleqq's general agents. The alternative is to let a request run
      on a bleqq agent within a quota, which is more product than AGT-05 asks for.
- [ ] **Who pays for bleqq's watch?** Default: bleqq. A bank's monthly cap and its AI off
      switch cover its own agents and Ask; the general finance regulation watch keeps
      running whatever a tenant sets, because it feeds the shared library.
- [ ] **What may a bank see of bleqq's watch?** Default: a read-only panel with each
      general agent's name, purpose, the jurisdictions it sweeps and its check cadence —
      no prompts, tools, budgets, run rows or costs.
- [x] **AGT-04's wording.** Done in PRD 0.4: AGT-04 in `PRD.md` and in
      `backend/apps/agents/app.md` now reads "the agents a bank adds for itself", and says
      such an agent writes only in its own tenant's zone.

## Questions your decision of 2026-09-20 raises (item 19, no editors)

Nothing waits for these: the consolidation of 2026-09-20 took a default for each and says so in
`docs/plans/briefs/NO_EDITORS_CONSOLIDATION.md`, `docs/DECISIONS.md` D-62 and ADR 0054. Change
any of them and the answer changes a task, not an invariant — except the last two, which would
change what four eyes means and are marked as such.

- [ ] **May a bank see which agent confirmed a fact?** Default: **yes**. The record's provenance
      names the proposing and the confirming agent, exactly as it already names an agent proposer,
      and the screen labels it machine-confirmed. The alternative is to show only "machine-
      confirmed" without naming the agents, which is one field fewer in the read and no other
      change.
- [ ] **What happens to a proposal no agent confirms?** Default: **nothing** — it stays open in
      the queue for ever, as an unreviewed proposal does today. No expiry, no auto-approval, no
      escalation. If you want a window (for example, "unconfirmed after 14 days appears on the
      console's own list"), it is a setting and a console filter, not a new state; an
      auto-approval after a window would remove four eyes and is a stop-and-ask.
- [ ] **How many independent agents read the library?** Default: **one confirming definition** to
      start, beside the sweeper and the re-check. "Several agents reading the library" is already
      true of those three; a second confirming definition, or one per record kind, is a chunk 11
      question.
- [ ] **Must the confirming agent differ in more than its definition?** Default: a different
      definition, prompt and key; the same model and provider are allowed. Requiring a different
      model would be a real independence gain and a cost and latency change, and it needs D-07's
      EU path settled first.
- [ ] **Does J-4 stay the golden path as written?** Default: **yes**, unchanged — "an agent
      registers a change and a proposal, the library editor approves in the console, the tenant
      sees what changed". It is the intervention path and it stays tested end to end. The
      agent-confirmed path is `PRO-S13`, whose journey half waits for chunk 5. Say the word if the
      agent path should become the journey and the person's path the variant.
- [x] **Who confirms a watch item's curation now?** (Your item 16, `q-editor-confirm`.)
      **Answered 2026-09-21: an agent of a different definition and key confirms, and the item
      reads machine-confirmed** (D-74). The backend is built (`watch-curation-confirm-backend`,
      2026-09-24): `POST /changes/{changeId}/confirmation`, the agent and key columns on a
      change's type, flags, scope terms and obligation links (watch 0002), and the
      machine-confirmed provenance on every read a bank or the console makes, the roadmap
      included. The 501 `not_built` answers are gone. The write goes through the **watch door**
      rather than the proposal door, so it adds no second exception to the library invariant.
      What differs from the note that stood here: a confirming agent's key never steps up, but
      a **person** who confirms or overturns a fact does, with a passkey (see the defaults under
      `watch-curation-confirm-backend` below). The console's Confirm control, its seed and the
      WAT-S4 journey are `watch-curation-confirm-frontend`'s.

      Still worth your eye, but not blocking: a curation confirmation carries no four eyes behind
      it. A proposal's does, through a check constraint on the proposal row; there is no proposal
      here, so this is the one confirmation in the product resting on the scope separation and
      the confirmer-is-not-the-suggester constraint alone. If an assurance review finds that too
      thin, the way back is to make curation a proposal like everything else, which costs a
      queue and nothing else.

- [ ] **Should any change still need a person?** (Would change what four eyes means.) Default:
      **no** — every proposal kind may be confirmed by an agent. A carve-out is defensible for a
      first-of-its-kind instrument, a retirement, or anything carrying a standard's term, and it
      would be one list in the approval logic.
- [ ] **Is an agent's approval enough for a record a bank relies on?** (Would change what four
      eyes means.) Default: **yes**, with the labelling that goes with it: machine-confirmed, both
      agents named, and the bank answering for its own interpretation. If a vendor review or a
      supervisor expects a person behind every library fact, staffing `library_editor` again is a
      staffing change and no rework — which is why the queue is built once, for both kinds of
      approver.

## The documentation gate's list of error codes (2026-09-20, first OAS sweep)

- [x] **`api_docs_gate.py` refuses a code that routes really do raise.** Done: `raisable_codes()`
      now derives the list from source, every `code=` literal under `backend/apps/` and in
      `config/api.py`'s handlers, so a truthfully documented code passes (checked 2026-09-25,
      `r2-plan-docs`). What follows is the question as it was asked. The gate checks every
      backticked RFC 9457 code in an operation's description against `RAISABLE_CODES`, a
      hand-typed list built from `apps/shared/errors.py`'s `STATUS_BY_CODE` plus what
      `config/api.py` raises. But `config/api.py` passes a logic `ValidationError`'s own code
      straight through, so a 422 really answers `check_required`, `name_required`,
      `languages_required`, `invalid_slug` or `platform_account` from the tenants app alone, and
      `taxonomy/http.py` adds `in_use`, `system_row`, `request_pending` and
      `idempotency_conflict`. None of those are on the list, so documenting one truthfully fails
      the gate. The tenants and agents sweeps worked around it by naming only listed codes in
      backticks and describing the rest as "a 422 for a field the caller can fix, each carrying
      its own `code`" — honest, but it leaves the integrator without the value to branch on.
      Default if you say nothing: the next sweep keeps doing the same. The fix is one of two
      things and both are yours, because one of them touches a gate: derive `RAISABLE_CODES`
      from the source (every `code=` argument under `apps/`), or add the proven ones to the
      list by hand as each sweep meets them. Eight sweeps remain, and every one of them will
      hit this.

## The boot guard costs thirty interpreter starts, and a busy laptop trips it (2026-09-21)

- [ ] **`apps/shared/tests_production_guard.py` is the one test whose cost is process startup,
      and it is the suite's most load-sensitive.** It proves each rule of the production-safety
      block by booting Django in a subprocess with a particular environment — about thirty of
      them, three at a time, each with a 120-second timeout. One boot costs 1.7 s on an idle
      machine. On 2026-09-21, with roughly ten agents and a four-worker test run on the same
      laptop, the same single test took 70 s once and 252 s the next time, failing once on the
      120-second timeout and once on a transient `ImportError` inside a boot. Running it
      entirely alone reproduced both, so this is the machine and not the parallel runner, and
      the test's own comment already records a similar incident on 2026-09-19 at six concurrent
      boots. Default if you say nothing: it stays as it is and an occasional red run on a
      saturated laptop is reread rather than chased. The alternatives each cost something you
      should weigh: raise the per-boot timeout (a hang then takes longer to report), or prove
      the rules in-process by reloading settings instead of booting (cheaper and far faster,
      but it stops proving that a real process refuses to start, which is the whole point).

## Chunk 3's rest: defaults taken and two open questions (2026-09-22)

`docs/plans/briefs/CHUNK3_TASKS.md` names these defaults, each already stated in
its task's commit body, and two open questions from its own "Open questions"
section. Copied here as chunk3-rest-T20 requires.

**Open questions**

- [ ] **Urgency and the rule that a tone is never chosen by a person (NFR-S10).**
      INPUT_DELTAS §1 says urgency has a "fixed ordinal and tone", yet the chunk 2
      registry lists urgency with the kind "pill_tone", so a library editor who
      proposes a new urgency row picks its tone. CHUNK3_TASKS.md left this open on
      2026-09-19 and had T3 leave urgency unchanged, refusing only fields named
      `tone` or `colour`, until you decided. **This looks already answered:**
      `docs/DECISIONS.md` D-48, "answered OK by Alex 2026-09-19 (item 1)", takes
      Option A — the five levels are fixed rows with the tone each already has, a
      library editor changes only labels, usage note and SLA days, creating a
      level answers 422, and `GET /vocab` entries gain `fixedRows` so the screen
      hides Create and reorder. But `fixedRows` does not exist anywhere in
      `backend/apps/taxonomy/`, so D-48's answer was never built. This chunk did
      not touch `apps/taxonomy/registry.py` or the urgency vocabulary screen (out
      of chunk3-rest-T20's owned paths) and is reporting the gap rather than
      building around it: either T3's own work predates D-48 and needs a follow-up
      task to add `fixedRows` and the 422 refusal, or something about D-48's answer
      needs revisiting. Flagging rather than guessing which.
- [ ] **Problem area ("Where" in the report form).** `tenant-obligation.html` was
      designed with a Where select (legal text, translation, scope, duty, source or
      reference, something else), and `console-problem-reports.html` was designed
      to filter and pill by it. Nothing in the rules branches on it, and it is not
      in INPUT_DELTAS §1's kind list, so under "enums in code are for kinds only" it
      cannot be a code enum. Chunk3-rest built the designed body
      `{description, versionNumber?, language?}` with no area column and no Where
      select, on both obligations and instruments. If you want the field, it
      becomes a tier-2 library vocabulary (a registry entry plus seeded system
      rows) in a later task.

**Defaults taken** (each stated in its task's own commit body)

- [x] J-6: one sample advice-only obligation was added (`from_prototype: false`).
      No prototype obligation was rescoped, because none is advice-only.
- [x] The FFFS 2017:2 provision tree and FFFS 2026:11 are sample rows taken from
      the instrument card, marked `from_prototype: false`. Never presented as
      verbatim law.
- [x] Seeded records carry no verifier. The fixture's verifier is a tenant user,
      so `verified_by` stays null until someone re-verifies; the card shows
      "by <name>" only when it is set.
- [x] An instrument's verified date is derived from its obligations, or is the
      fixture anchor date when it has none.
- [x] A provision is shown on its instrument's card, under the instrument's own
      source link and verified date, and is reported through the instrument's
      "This looks wrong" (see also the open question on the Where field above).
- [x] `GET /problem-reports` (a list) moves to chunk 4; `GET /authorities` moves to
      chunk 5, with `console-sources.html`, which builds its add form. An
      instrument's authority is read embedded in `GET /instruments/{id}` until then.
- [x] Lineage and version lists are embedded in the detail reads (`GET
      /instruments/{id}`, `GET /instruments/{id}/provisions`); there is no `GET
      /instruments/{id}/relations` or `GET /provisions/{id}/versions`. The
      obligation detail cites provisions by reference and path, without their
      text; the card shows none.
- [x] `GET /instruments` filters by regime, `q` and `outsideFootprint` only, and
      takes no `asOf`. The Instruments tab lists every visible instrument with its
      in-force dates; "As of" applies to obligations only. `GET /obligations` has
      no tag filter. The unused designed filters are deferred.
- [x] The footprint scope rule sits in one place, `library/reading.py`: an
      instrument's scope is its regime, an obligation's scope is its own terms
      plus its instrument's regime. Neither inherits a jurisdiction term, because
      none is seeded.
- [x] The footprint preview counts obligations only (how many it hides and
      reveals), never their titles and never instruments — a footprint change
      never hides or reveals an instrument row by itself.
- [x] `?lang=` is accepted only on the diff reads (obligation and provision).
      Everything else follows `language_order`, and `translations[]` feeds the
      language chips.
- [x] Re-verification needs `proposals.review` plus a step-up — the stricter of
      the brief and the UI plan.
- [x] Re-pointing records when library lists are merged stays in chunk 4
      (`proposals/apply.py`). `relation_type`'s usage count also stays hardcoded 0
      (`registry.py`'s `_no_usage`) even though `instrument_relations` now uses it;
      wiring a real count is not INV-01 or INV-02 work.
- [x] INV-S9 stays skipped (R3, tenant-private records). FP-S4 stays fixme: its
      backend half is proven (`apps/taxonomy/tests_scenarios.py::test_fp_s4`), but
      its journey still waits on the feed, roadmap and briefing screens to exist
      alongside the inventory's own "Show outside our scope" switch.
- [x] No "Adopted" row on the instrument card, because no such data exists.

## A banking group with several regulated companies (2026-09-22)
- [ ] You want groups like SEB handled: several legal entities under one tenant, each
      narrowing the group's regulatory scope for itself rather than sharing one, and some
      members working across several entities while others stay scoped to one. D-69
      records the direction you chose. **It is design only — nothing is built**, and it
      reshapes `FootprintTerm` and the eleven call sites already shipped in R1 (FP-01 to
      FP-04), plus TEN-02's `LegalEntity`, which does not exist until chunk 8. Say when
      to schedule a proper planning pass for it (a brief, the way `AGENT_ACCESS.md` got
      one, before chunk 8 or as part of it) — it should not land as a slice on an
      unrelated push. That brief is `docs/plans/briefs/AGENT_ACCESS.md`, and its entry
      scope is one more reader of the footprint this reshapes (D-70).

## Inventory search and filters (2026-09-25, `inventory-search-filters`)
- [x] **Approve the chosen design** (D-104). Taken from your "Go ahead" of 2026-09-25, whose
      message was cut off after those words; say if you meant something else. The part that
      needs no R2 work is built: the search bar, the Filters sheet, the three quick filters,
      filter values bounded by the scope, and Ask at `/ask`.
- [ ] **The Instruments tab.** Its search bar finds instruments by reference or name. Say if
      it should find provisions there instead.
- [ ] **Team scope and the withheld reading (R2).** My scope equals the bank's scope until teams
      (TEN-03) give each person a slice, and a record outside your teams' scope will show only
      whether it applies once the register lands (chunk 8). Both belong in the R2 plan, next to
      D-69's entity scope.
- [ ] **Search inside the bank's own filters.** Applies to us, Compliance status, Owner, Owning
      team and Our tags now sit in the Filters sheet (2026-09-30) and narrow the list, but the
      search bar still narrows only by Instrument, Regime, Service, Duty type, As of and the scope,
      because `POST /search` does not take the bank's filters. The proposal: `POST /search` takes
      them by the obligations list's own rule, and while any of them is set a search returns
      obligations only, since a provision has no applicability, status, owner or tag of its own.
      Say yes and it is built.
- [ ] **The Windows tab-bar screenshot.** The tab bar now reads "Ask", so
      `frontend/tests/e2e/navigation.journey.spec.ts-snapshots/tab-bar-chromium-win32.png` is stale.
      The Linux one is re-recorded; run `npx playwright test navigation --update-snapshots` once on
      Windows and commit the new file.

## Landed from `origin/claude/r1-integration` (2026-09-23, lost-content)

Two designs lived on `origin/claude/r1-integration` and nowhere on main. Each landed
only on your own answer in chat to the session that merged it, never on an approval
relayed by an agent: (b) D-75 in `f753830`, and (a) agent access on your answer of
2026-09-23, "Land the design now as decided". Their decision rows took the numbers
`docs/DECISIONS.md` had reserved for them, matched by title and never by arithmetic.

- [x] **Keep the branch that holds them.** Both designs are on main now, so
      `origin/claude/r1-integration` no longer has to be kept for these two; whether it
      holds anything else worth keeping is yours to judge before it goes. Originally: the
      full designs were the commits `cee7cf2` and `b5b70c5`, and only that branch held
      both.

### (a) PRD 0.5: agent access, the agents a bank runs itself (commit `cee7cf2`, landed 2026-09-23)

A bank registers its own agents (a coding agent, a product agent, a procurement
agent, an internal assistant), narrows each to the departments and products it
serves, and gives it a service key or a personal access token. The agent only
reads, through MCP or the API; it reaches the bank's register only after two people
holding `security.manage` switched tenant reach on. Module ACC (ACC-01 to ACC-09 in
chunk 11, ACC-10 in chunk 13). It landed as the PRD 0.5 row and module, ADRs 0055 to
0057, the brief `docs/plans/briefs/AGENT_ACCESS.md`, and scenarios in the agents,
governance, identity, integrations, register and taxonomy specs. Nothing ACC is
built: those are specs, decisions and skipped test stubs.

Its decisions, by title, with the numbers they landed under (the branch numbered them
D-68 to D-73, and its PRD 0.5 row cited "D-63 to D-68"):

- "What a bank's own agent may read": D-76 (D-68 on the branch)
- "How a bank's own agent authenticates": D-77 (D-69 on the branch)
- "How an agent access entry is narrowed": D-70
- "What a bank's agent gets when it asks what applies": D-71
- "How a bank lets its own register leave its zone": D-72
- "When agent access is built": D-73

Its seven open questions, each answered by default by your answer of 2026-09-23. The
build takes the default named in each; nothing here blocks it, each is reversible, and
you can still overrule any one by saying so in chat.

- [ ] **Comments.** **Answered by default** (Alex, 2026-09-23: "Land the design now as
      decided"). Default: the structured notes on the entry are in (the applicability
      reason, the status note, "how we read this rule"), and COL-01 comment threads are
      out, so there is no `comments:read` scope. Your free text said the agent should
      reach "any comments they provided per entry", and your answer on what it reads
      chose register decisions alone. Say if it is the other way round. Reversing it
      adds a `comments:read` scope and a decision about mentions of people who never
      agreed to a machine reading them (D-76).
- [ ] **REG-04 in chunk 8.** **Answered by default** (Alex, 2026-09-23: "Land the design
      now as decided"). Default: chunk 8's order stands, so "How we read this rule"
      stays a cuttable Should below the descope line. It is the single field that turns
      a list of obligations into an answer a developer can build from, so moving it
      above the line is still recommended; D-26 made the order of a chunk's list the
      thing that protects work, so only you can reorder it (D-73).
- [ ] **`tokens.create` defaults.** **Answered by default** (Alex, 2026-09-23: "Land the
      design now as decided"). Default: Admin, Compliance officer and Owner hold it;
      Approver, Contributor, Reader and Auditor do not, and a bank may grant it to any
      role. An auditor running automated evidence pulls is a real case, so say if
      Auditor should have it by default (D-77).
- [ ] **Credential expiry.** **Answered by default** (Alex, 2026-09-23: "Land the design
      now as decided"). Default: 90 days for both a service key and a personal access
      token, settable per environment (`AGENT_ACCESS_KEY_MAX_DAYS`,
      `PERSONAL_TOKEN_MAX_DAYS`), and a credential cannot be issued without one. Say if
      a service key should be allowed to live longer (D-77).
- [ ] **A bank's own model endpoint.** **Answered by default** (Alex, 2026-09-23: "Land
      the design now as decided"). Default: a bank running its agent on a model endpoint
      outside the EU is the bank's decision, as pulling its own register into its own
      agent is, which is what makes it compatible with D-07. The assurance pack states
      it plainly, the tenant switch's approval and the access log are recorded, and we
      do not police the endpoint. The first procurement review will ask what we do about
      it (ADR 0057).
- [ ] **An auditor's agent.** **Answered by default** (Alex, 2026-09-23: "Land the
      design now as decided"). Default: the bank registers an external auditor's agent
      like any other entry, under the named engagement, and it ends when the engagement
      does: the bank revokes the entry, and its credentials expire in any case. It is a
      third party inside the bank's tenant, so if that is wrong, TEN-06's support access
      grants are the nearer pattern.
- [ ] **Where the tab lives.** **Answered by default** (Alex, 2026-09-23: "Land the
      design now as decided"). Default: agent access is built as the second tab of the
      Agents screen, per your answer. The two tabs must read as different things,
      because one kind of agent writes on our schedule and the other only reads on the
      bank's; each tab states in one line what it is, and the access tab says read-only.
      Confirm once you see the screen card.

The CLAUDE.md text that comes with it. No agent edits CLAUDE.md, so it did not land
with the design; add it yourself:

- [ ] Section 3, the R2 row's outcome ends: "tenant-controlled agents, agent access for
      the agents a bank runs itself".
- [ ] Section 5, the bullet that starts "Tenant content never reaches logs" becomes:
      "Tenant content never reaches logs, Sentry, analytics or an unapproved model
      endpoint. A bank's own agents read through agent access: their scope is the
      bank's footprint narrowed by the departments and products they serve, never
      widened; a record outside it answers 404; they write nothing in R2; and they
      never narrow silently, so every answer states the scope it was answered in and
      names what it could not see. The bank's register leaves the zone only after two
      people holding `security.manage` switched tenant reach on, and a personal access
      token acts as its person, can never step up and dies with them. PostgreSQL with
      pgvector everywhere; there is no SQLite."

### (b) D-75: who decides whether an obligation applies (commit `b5b70c5`)

Your words of 2026-09-22, as that commit quotes them: "does not need a second
sign-off with passkey. That is overkill for 'what applies'. It is enough that one
compliance person sets it, with a confirmation dialog before it's stored, and that
an audit event was recorded".

The rule it would replace is PRD REG-01 as it stands: applicability "changes only
through a request that a second person approves. Many pending requests can be
decided in one call, with four eyes on every row", which CLAUDE.md section 5's
"Four eyes, enforced by a check constraint, with a passkey step-up on approvals"
covers. D-75 instead lets one holder of `applicability.approve` set it directly
after a confirmation dialog, with one audit event naming the person, the value
before and after and the reason: no request, no second approver, no step-up, and a
pasted batch is one confirmed call with an audit event per row. Risk acceptance
keeps its four eyes, and "applies" and "we comply" stay separate facts. Nothing in
REG is built (chunk 8, R2), so it changes what gets built, not what exists.

Everything it changes, all in the documents:

- PRD: REG-01, J-10 and AC-REG1 (today "an approver with a fresh step-up decides 93
  pending unit requests" and a request the caller filed answers 409
  `four_eyes_violation`), plus a version row. That row is 0.6, because 0.5 was kept
  for (a).
- The register spec (`backend/apps/register/app.md`): its context, the REG-01 row,
  AC-REG1 and the acceptance bullet on requests, and REG-S1, REG-S2, REG-S4 and
  REG-S12 to REG-S16 (J-10's journey), with their test stubs and journey titles.
- Decisions: D-44 and its ADR 0038 ("many pending applicability requests are decided
  in one call, with four eyes on every row") are superseded. D-41 and D-42 and their
  ADRs 0035 and 0036 lose the applicability request table they extend, and D-42's
  "an approved 'applies'" becomes a confirmed one.
- The four-eyes guard (`backend/apps/shared/tests_four_eyes.py`) no longer lists
  applicability among the tables it must grow to cover. The chunk 8 rows of
  `docs/plans/UI_Implementation_Plan.md` lose their request, approve and decide
  routes. The chunk 8 task briefs (`CHUNK8_TASKS.md` and `FEATURES_0_3_TASKS.md`)
  have tasks that file, approve and decide requests. Those tasks are marked to be
  planned again before chunk 8 starts.
- `applicability.request` retires when chunk 8 builds REG-01.

The commit that carries this text makes all of these changes, on the local branch
`wt/r1w1-lost-content-d75`. `b5b70c5` is the pushed original, and it covers only
REG-01, J-10 and the four register scenarios. The commit merges only after you give
your own answer in chat to the session that merges it.

- [x] **Confirmed 2026-09-23 by the merging session.** Alex gave D-75 in chat on 2026-09-22, in the words quoted above, directly to the session that merged it; the merge commit records them. Originally: Confirm or decline D-75 in chat to the session that merges the build. That
      session merges this change only on your own answer. In its merge commit it ticks
      this item with the date and your words, and brings this section up to date.

## The calendar feed carries every roadmap date, whatever the date's precision (2026-09-21, HOM-04)

- [ ] **ADR 0045 says the feed carries dates "with a day-precision key date today or later";
      the built feed carries every date the roadmap carries.** The two are the same date for
      almost every reform, because a change is registered with day precision unless somebody
      records otherwise. They part when a reform is dated only to a month, a quarter or a
      year: the roadmap shows it with its precision beside it, and a calendar client would
      draw the same date as one all-day event and put a reminder on a day nobody published.
      Filtering it out was built and then taken out again, for a reason worth your ruling: the
      precision lives on `regulatory_change`, a library record, and reading it inside the
      module that writes a bank's `calendar_feed` rows is the exact shape
      `apps/shared/tests_library_fence.py` refuses (a module that names a library model and
      calls a write). The alternatives are each somebody's decision: carry the precision on
      `RoadmapItem` so the feed can read it from the roadmap it already asks (a contract
      change in `c6-home-api-contract`'s shape), have the feed emit a vague date as an event
      spanning the month or quarter (a calendar can say that, and it is arguably the truer
      entry), or leave it as built and let a vague date show as one day, which is what the
      roadmap page already shows. Default if you say nothing: it stays as built, and a feed
      never disagrees with the roadmap page beside it, which is the rule chunk 6 ruling 5 set
      for these two reads.

## lib-instrument-card-fixes: the instrument card's lineage headings and empty text (2026-09-23, INV-01, INV-02)

- [ ] **The lineage headings read "Implements" going out and "Amends this instrument" coming
      in, where the design card says "Amended by" and "Elaborated by".** Relation types
      (`implements`, `elaborates`, `amends`) are vocabulary rows a platform admin can add to
      or relabel, and each has one label. The card now groups the lineage by relation and
      direction with no pair hard-coded, so a new relation type shows up without a deploy:
      an outgoing group is headed by the label itself, and an incoming one by the label
      followed by "this instrument" (in Swedish "den här rättsakten"). "Amended by" needs a
      second label per relation type, said from the other side. Default if you say nothing:
      it stays as built. If you want the design's wording, relation types gain an inverse
      label (a vocabulary change, one more label per row, in every content language) and
      the card uses it for the incoming groups.
- [x] **The empty provision tree says "The provision tree appears here once the library holds
      it."**, where `design/screens/tenant-instrument.html` still says "as the library editor
      approves it". bleqq staffs no library editor (D-62), so the screen names no approver.
      The design card's lineage headings and this sentence are still the old wording; whoever
      next edits `design/` should bring the card in line, or tell us to follow the card.
      Done (lib-standard-presentation): D-62 settled it, so the card's empty line now reads
      as the screen does, and the card draws a standard's licensed-text state too.

## proposals-decide-hardening (2026-09-23): an agent confirms obligation versions only (D-79)

- [x] **An agent may no longer approve a vocabulary or term proposal; it waits for a person.**
      **Answered 2026-09-23, and lifted by `vocab-agent-confirm`:** see the next section.
      Only an obligation version can record that an agent confirmed it (`verified_origin`,
      `verified_by_agent`); a vocabulary row, its labels and a taxonomy term have no such
      columns, so an agent's approval of one would have read as a person's check (INV-05).
      The approve route now answers 409 `person_review_required` to a reviewing key on any
      kind but `new_obligation_version`, and an agent may still reject one. With
      `library_editor` unstaffed, that means every proposed flag, list value or term waits in
      the console queue for you or someone you name. Default if you say nothing: it stays
      this way. The alternative is machine-confirmed provenance columns on every library
      list and on terms, so an agent can confirm those too: say if you want that planned.

## vocab-term-provenance (2026-09-23): the columns for D-79's alternative are built; the 409 waits for your yes

- [x] **Say, in your own words, whether an agent may now approve vocabulary and term
      proposals.** **Answered 2026-09-23, in chat to the session orchestrating the R1
      build, which put it into the repository as the `vocab-agent-confirm` brief
      (`docs/plans/r1-waves/wave4.json` on `claude/r1-plan`).** Asked "An agent can now
      approve proposals (D-62), but vocabulary lists and taxonomy terms have no column to
      record machine-confirmed provenance. How should agent approval of those proposal
      kinds work?", you chose "Add provenance columns now": "Every library list row and taxonomy term gains the machine-confirmed provenance an obligation version has, so agents can confirm them too. More migrations and screens in wave 2, but no human bottleneck on vocabulary." You declined "Refuse until provenance
      exists". Done in `vocab-agent-confirm`: the 409 is lifted for every
      `vocabulary_*` and `term_*` kind (the rule stays keyed on the kinds whose record can
      name its confirming agent, so a kind added without that still waits for a person),
      `library-confirmer` v2 decides the list and term kinds, D-79 records the lift, and PRO-S13 and
      ID-S31 prove it with a vocabulary kind. What follows is the original question. The build plan records your 2026-09-23 answer to the box above as the
      alternative (provenance columns), but it reached this work relayed through the plan,
      not in your words, and the box above is still open. So only the half that changes
      nothing about who may approve was built: every library list and every taxonomy term
      now records who confirmed the approval that wrote its wording (`user` or `agent`), the
      confirming agent, and the proposal, through which the proposing agent is named. Under
      an agent's approval every label it writes, the original included, is stored
      machine-made, and an agent never clears that mark. A person's approval confirms the
      labels it writes, and a row the agents worded keeps naming them until a person has
      approved all of their wording, so a person fixing one Swedish label never makes the
      agents' English read as checked by a person. The list and
      term reads (`GET /vocab/{list}`, `GET /vocab/{list}/{key}`, `GET /taxonomy/terms`)
      return it. The 409 `person_review_required` stays, and the confirming agent's
      definition (`library-confirmer` v1) still leaves list and term proposals to a person.
      Default if you say nothing: it stays so. If you say yes, one follow-up removes the 409
      and its code, amends D-79, lets `library-confirmer` decide every kind, names the run on
      the audit row of an agent's retire, restore or merge, and extends PRO-S13 and ID-S31
      with a vocabulary kind.
- [ ] **A risk to weigh with that yes.** After the lift, a list label an agent confirmed is
      stored machine-made, but no bank-facing screen marks a machine-made list label on a
      pill today, and the console's vocabulary screen shows a row's confirmation only from
      the next wave. Until those screens show it, a bank reads an agent's Swedish label for a
      flag exactly as it reads a person's.

## proposals-reads-agent-visible: which version a reviewer decides a proposal against (2026-09-23, PRO-02)

- [ ] **An open proposal is compared with the version in force today; once approved, it is
      compared with the version just before the one it wrote.** The two differ when an
      approved version is still waiting for its date. Example: version 1 is in force, version
      2 is approved to take effect next month, and a new proposal is opened. The reviewer
      sees version 1 against the new text, so the diff also shows version 2's changes as if
      the new proposal made them. Once approved, the new proposal becomes version 3 and reads
      against version 2. A rejected proposal also stays compared with today's version and
      moves with the calendar. The API descriptions now say exactly this (`ProposalDetail`,
      `currentSummary`, `scopeBefore`). The alternative: compare an open proposal with the
      latest version, the one its approval will follow, so the open and approved views match,
      and pin a rejected one to the version in force on the day it was rejected. Default if
      you say nothing: it stays as built, which is what the brief asked for ("open proposals
      keep today's in-force version").

## agent-flow-run-guards: what an agent files names its run (2026-09-23)
- [ ] **Default taken: an agent's key must name an open run of its own on
      `POST /changes` and `POST /proposals`** (AGT-01, PRO-01): every key that registers a
      change, and every key bound to an agent that files a proposal. Naming none, or a closed
      one, answers 422 `run_not_open`; another key's run answers 404, as does any run a
      person names. A bank's own key, which is bound to no agent, still files a proposal
      without a run in R1, as a bank's person does, and every watch write (a run, a source
      check, a change and anything on one) refuses it with 403 `tenant_agents_not_available`
      whatever scopes it holds. Say so if a bank key's proposal should need a run too: a
      bank's key cannot open one in R1, so that would stop bank keys proposing until
      chunk 11 brings a bank's own agents.
- [ ] **Default taken: finding similar records names no run** (AGT-01, AGT-S1).
      `POST /search/similar` is a read, so it takes no `agentRunId` and leaves nothing
      behind to trace; AGT-S1 therefore says "each write references the run" rather than
      "each step". Every write of the flow (opening and closing the run, a source check, a
      change, a proposal) names it. Say so if you want the lookups an agent makes traced to
      its run as well: that is an optional, checked `agentRunId` on the similar-records call.

## agents-confirmer-definition: the confirming agent ships as a draft (2026-09-23, D-80)

Nothing waits for these; each has the default the build took.

- [ ] **The confirming agent's decisions are logged with metadata it reports itself.** A
      confirming agent's approval, correction or rejection now has an AI-log purpose of its
      own, `agent_review`, and the model and model version on that row are the agent's own
      account, exactly as D-66 has it for the "So what?" (D-80). Default: accepted in R1 as
      a reporting boundary, because every agent is bleqq's own; it becomes a trust boundary
      the day a bank runs its own reviewing agent, which is R2's agent-access work.
- [ ] **`library-confirmer` v1 ships with no labelled evaluation case.** Its definition,
      prompt and key are its own and it may share the sweeper's model (your default of
      2026-09-20). Its `evals/README.md` names the four kinds of case it will be scored on
      (approve, correct, reject, leave open), but none is written yet, so the definition
      stays `draft` and no run of it is meant to decide anything. Default: it stays a
      draft until the rows, a scoring track and a first baseline exist; publishing it is a
      platform admin's act (AGT-03, R2). Say if you want the rows authored before then.
- [ ] **A proposal the confirming agent leaves open has no reason kept anywhere.** It
      leaves a proposal open when the proposal is outside the sector scope or its sources
      contradict each other. A run's stats count only model calls and fetches, and no
      proposal field holds an agent's "not mine to settle", so the next run reads the same
      proposal again, and oldest-first order puts it at the front each time. Default: it
      stays so in R1. The run lists `new_obligation_version` proposals only, so vocabulary
      and term proposals, which are a person's, never cost it a model call. Its decision
      and model-call budgets cap what a stuck proposal can cost, and the console queue
      shows a person what is waiting. Say if you want a leave-open outcome with a reason
      of its own: a proposal note or a counter on the run, and a way for the queue to skip
      what an agent already left open.
- [ ] **Hand-off: the approve and reject bodies must carry `AgentDecision` before any run
      of the confirming agent decides anything.** The definition names the object on both
      tools. Today `ProposalApproveBody` is a `WriteBody` and refuses the field with a 422,
      and `ProposalRejectBody` is a plain `CamelSchema` that drops it without a word, which
      would leave a model call unlogged (AUD-02). The package that wires D-80
      (proposals-agent-decision-log) makes the reject body a `WriteBody` and requires
      `decision` from a key caller on both routes. Default: the definition stays `draft`
      until then, and its tool descriptions say "once the route accepts it". This is a
      note to the next package, not a question.
- [ ] **Should a bank read the confirming agent's reasoning?** Each decision the confirming
      agent makes is logged under `agent_review` in the platform's zone, because its run
      is the platform's. Every row in that zone was readable by every bank's
      `ai_log.read` holders. A decision is about a proposal, and another bank may have
      filed it, while a bank today sees only the proposals it filed itself. Default: the
      library read policy on `ai_generation` leaves `agent_review` out, the platform
      alone reads those rows, and a bank still sees on the record itself which agents
      proposed and confirmed it (D-62). A watch item's curation confirmation (D-74)
      follows the same rule, although the item is one every bank reads. Say if a bank should read the reasoning behind a
      record it relies on. That would take a narrower read, for example the decisions on
      applied proposals only, and never the rejections of other banks' filings.

## agents-sector-scope-eval: the two AGT-08 tolerances are defaults (2026-09-23, AC-AGT1)

- [ ] **In-scope accuracy and standard-term accuracy may not fall at all under their
      recorded baseline.** Both tolerances in `backend/eval/tolerance.json` are 0, with
      their reasons in its `_rationale`. Each metric is the mean over all 60 classification
      texts, where one text is 0.017, so any tolerance of 0.017 or more lets one of the four
      off-sector texts be registered, or the law that cites a standard be tagged, without a
      red build. That is the failure AGT-08 exists to prevent, and the screen's tolerance is
      0 for the same reason. Two things 0 does not settle, for your ruling: a real,
      non-deterministic classifier that flips one text between runs turns the build red
      until the baseline is re-recorded; and a change that puts one text right and another
      wrong keeps the mean and passes. Gating the off-sector and cites-a-standard texts on
      their own would close the second, but needs the baseline to record a value per kind
      of text, which it does not today. Default if you say nothing: 0 for both, and the
      report's lines per kind of text are read by the person recording the baseline.

## search-eval-gate: the release gate does not check search quality yet (2026-09-23, SRC-05)

- [ ] **The retrieval track of the release gate is unrecorded until D-09's key arrives, so a
      retrieval regression would not fail CI until then.** The real retriever is wired
      (`apps.search.eval:Retriever`, hybrid search over the sample library) and SRC-S8 proves
      the gate fails when a recorded score drops, but with only the mock embedder there is
      nothing honest to record: a mock can never set the bar. Nothing to do beyond the D-09
      key already listed under "Before the first test deploy"; the run that chooses the
      model records the baseline and removes this line (`backend/eval/README.md`). The ties
      are fixed (tax-jurisdiction-derivation, 2026-09-23): hybrid search now breaks them on
      the record's stable key, the kind, the language and the start date, never on an id,
      so every question comes back in the same order from one fresh database to the next.
      Only D-09's key remains, plus one thing that run needs that is not yours: a settings
      route with a real embedder and a throwaway database (today's test settings fix the
      embedder to the mock).

## tax-jurisdiction-derivation: where a record's derived jurisdictions show (2026-09-23, FP-04, D-28, D-29)

- [ ] **A record's scope block and its "outside our scope" reason now list the
      jurisdictions its instrument's rules reach.** They are derived at match time and never
      stored, as D-28 and D-29 say, and the card shows the scope the rule matched on: a
      Swedish obligation shows one pill, Sweden, and a Union one five pills, European
      Union, Sweden, Denmark, Norway and Finland. The API marks that Union group as all
      selected, but the card folds a group into one "all" pill only for services, so it
      lists the five. An obligation hidden by a Denmark-only scope says it is outside by
      its jurisdiction, Sweden. A standard's obligation lists none (International is
      mirrored by no term, D-38). Two other readings: the card folds a fully selected
      jurisdiction group into one "All jurisdictions" pill, as it does for services; or it
      shows only the instrument's own jurisdiction, or none, while still matching on all
      of them. Default if you say nothing: the card lists every derived term as its own
      pill, because the card and the rule then cannot disagree.

## Ask sends a reader's question to the model (search-ask-backend, 2026-09-23)

- [ ] Ask's backend now works: `POST /ask` sends the question a reader types, and the
      library passages it rests on, to whatever `LLM_PROVIDER` names. Everywhere it runs
      today that is `mock`, which answers from the passages and sends nothing anywhere.
      `docs/runbooks/RAILWAY_VARIABLES.md` still lists `anthropic` for the Railway test
      deploy (D-07), and an Anthropic key for it is on your list above. The moment both
      are set, a tester's typed question goes to Anthropic's own endpoint, which offers US
      or global inference and not the EU pin D-07 waits on. Say which it is: keep
      `LLM_PROVIDER=mock` on the test deploy until the EU path is contracted, or approve
      Anthropic's endpoint for the test deploy's made-up banks, knowing a question is
      whatever the tester types. Default if you say nothing: nothing changes in code, and
      the deploy follows whatever you set.

## i18n-en-sv-switch: the interface language picker has no design card (2026-09-23, I18N-02)

- [ ] **Confirm how a person picks their interface language, or draw it.** The shell card
      (`design/screens/tenant-shell.html`) shows the account menu and the More sheet without
      a language choice, and the prototype has none either (its English/Svenska chips switch
      the content language of an obligation, not the interface). Default taken without
      waiting: a "Language" group in the rail's account menu, between My sessions and Sign
      out, holding one radio per interface language, each named in its own words ("English",
      "Svenska"), the language in use marked, the menu staying open so the switch is seen to
      land, and a short error line under the group if the save fails. The More sheet below
      1024 px lays the same group out flat as touch rows. Say so if you want it elsewhere, for
      example as a setting on a profile page, and the design card follows.

## api-docs-identity-auth: a passkey prompt gives up after two minutes, and re-enrolment stops at one bank (2026-09-23, ID-02, ID-04, ID-06)

- [ ] **Web Authentication Level 3 (W3C Recommendation, 25 August 2026, §15.1) recommends a
      ceremony timeout of 5 to 10 minutes, default 5, and challenges that stay valid about
      that long (§13.4.3); `CHALLENGE_TTL_SECONDS` defaults to 120.** So a person who takes
      longer than two minutes over a passkey prompt (finding the security key, a phone that
      has to wake for a hybrid sign-in, a screen reader user) gets `challenge_expired` and
      starts again. The spec's range comes from WCAG's "Enough time". Raising the default to
      300 is one setting and changes no invariant: challenges stay single use, and the
      registration and step-up ones stay bound to the person and session. It was left alone
      because the package that found it was documentation only. Every lifetime the published
      descriptions and examples quote is read from its setting when the API loads, so they
      follow the setting either way. Default if you say nothing: it stays at 120.
- [ ] **Re-enrolment signs a person out only in the bank that re-issued it.** Re-issuing
      someone's enrolment (a bank admin, or the console acting for a bank) retires every one
      of their passkeys everywhere, because passkeys belong to the account, and then revokes
      "every" session. But it runs with that one bank activated, and row-level security hides
      the person's sessions in any other bank they belong to. Those sessions keep refreshing
      until their absolute limit (`SESSION_ABSOLUTE_HOURS_DEFAULT`, 12 hours), although the
      person is back to awaiting enrolment. Reaching past one bank's rows from inside a bank
      is a zone decision, so it is yours. Either the product says re-enrolment ends
      sessions in the acting bank only, or re-enrolment revokes the other banks' sessions
      through one narrowly scoped function the schema owner holds, like the retention purge.
      It predates this package and was found while checking that `GET /me/sessions` lists
      only this bank's sessions. Default if you say nothing: it stays as built, and the
      published description of `GET /me/sessions` says a person sees only this bank's
      sessions there.

## watch-curation-confirm-backend: a watch fact's confirmation, and who may give it (2026-09-23, D-74, WAT-03, WAT-04)

The backend half of D-74 has landed: `POST /changes/{changeId}/confirmation`, the person,
agent and key columns on a change's type, flags, scope terms and obligation links (watch
0002), and the machine-confirmed provenance on the change, feed, console and roadmap reads.
The bank's change page and feed already say "Machine-confirmed" for an agent's confirmation
and keep "Confirmed by a library editor" for a person's; the console's Confirm control, its
seed and the WAT-S4 journey are still to come (`watch-curation-confirm-frontend`). Nothing
blocks. Four defaults were taken; say if any is wrong.

- [ ] **A person's confirmation needs a fresh passkey.** An agent of another definition is the
      routine confirmer and never steps up (a key cannot). A person holding
      `proposals.review` may confirm instead, and may overturn a fact somebody confirmed
      through `PATCH /changes/{changeId}` or `PUT /changes/{changeId}/obligations`, but only
      with a fresh passkey assertion, recorded on the audit row, because either is a person
      intervening in the agents' curation, which is how approvals are treated. The console
      design card (`design/screens/console-change-facts.html`) still says "No passkey:
      confirming a fact is not an approval"; it predates D-74 and the frontend package will
      follow the rule. Default if you say nothing: the passkey stays.
- [ ] **A bank sees both agent names on a machine-confirmed watch fact.** Each fact names the
      agent that suggested it and the agent that confirmed it, as a library version does under
      D-62's default. The agent's reasoning (the `agent_review` row) stays the platform's,
      as the D-80 entry above says. Default if you say nothing: both names stay visible.
- [ ] **A library editor's own filing is a suggestion too.** A change a person registers by
      hand now carries its type as a suggestion, like its flags and links always were, where
      the reads used to show the type of such a change as settled. It matches what the route
      already promised ("stored as a suggestion, whoever sent it") and keeps "confirmed" to
      mean the confirm route was used. Default if you say nothing: it stays a suggestion.
- [ ] **Nobody confirms a watch fact they filed themselves, a person included.** D-74 says the
      confirming agent is never the suggesting one. The same rule now holds for people: a
      library editor who files or corrects a type, a flag, a term or a link is named as its
      suggester, and the confirm route answers 409 `own_suggestion` if that same person then
      tries to confirm it; another person, or an agent of another definition, may. A check
      constraint holds it in the database as it does for agents. Without it, one editor could
      file a fact and settle it for every bank alone, which nothing on the fact would show.
      Default if you say nothing: one person cannot file and confirm alone.

Built beyond the brief, for the reviewer: the confirming agent names the **type it checked**
by its key (`changeType: "adopted"`), so a type corrected while the agent was reading is
refused rather than confirmed unread; and each of the three curation writes locks the
change's row before it reads what is confirmed, so a confirmation cannot land between a
call's check and its write (proven with two real sessions). The suggesting **key** is stored
beside the suggesting agent (`suggested_by_api_key`), so the confirm route can say which
refusal it is:
409 `own_suggestion` when the very key that filed a fact tries to confirm it, 409
`same_agent` when another key of the same agent does. The check constraints refuse both on
their own. A key bound to no agent names no suggester, and cannot confirm anything. Two notes
for later packages, not questions: `backend/agents/library-confirmer/v1/definition.yaml`
does not yet list the confirm route as a tool (its package owns that file this wave), and
`backend/apps/watch/app.md`'s context still says every classification waits for "a person"
to confirm it, which `r1-close-and-readiness` rewords when it sets WAT-03 and WAT-04 to built.

## tax-nordic-seed: Kapitalmarkedsloven has no issuer in the sample library (2026-09-23, FP-04)

- [ ] **Folketinget as an authority.** The Danish sample act (`dk-lov-2017-650`, Lov om
      kapitalmarkeder) is filed without an issuing authority. Retsinformation.dk states that
      Folketinget passed it ("Folketinget har vedtaget ..."), but Folketinget's own site,
      ft.dk, answered this build's fetches with a challenge page, so its address could not be
      verified, and the rule is to invent nothing. The Norwegian act names Stortinget, whose
      site answered. Default if you say nothing: the Danish act stays without an issuer until
      someone files Folketinget (key `folketinget`, `https://www.ft.dk/`) after checking the
      address, and then sets it on the instrument through a proposal.

## lib-standard-e2e-seed: the first standard exists for tests and E2E only (2026-09-23, INV-08, FP-01)

- [ ] Default taken until you answer "Legal, before any standard is seeded" above:
      ISO/IEC 27001:2022 and its one conformance duty live in
      `backend/apps/library/fixtures/e2e_standard.json`, which only `seed_e2e`
      loads. `prototype_data.json`, which `seed_demo` loads, holds no standard,
      and `check_prototype_data.py` refuses one there. The edition is titled by
      its reference alone, never its official title, and the duty's wording is
      ours. When you answer yes, moving the rows into the prototype fixture is
      the whole change.
- [ ] The instrument's national-adoptions note names no adoption reference: the
      Nordic adoptions (SS-EN, DS/EN, NS-EN, SFS-EN) were never verified, so the
      note says only that each national body adopts the edition under its own
      reference. A person verifies them before the note names any.

## ai-log-read: a shared "So what?" reads each bank's own review state (2026-09-23, AUD-02)

- [ ] **A library "So what?" in the AI log shows the reading bank's own review, not one
      shared state.** The row is one per change and every bank reads it; no bank may move it
      (chunk 5 ruling I), and D-62 leaves the library to agents, so nobody would ever move it
      and the log would show "draft" forever beside a bank's confirmed case. The default
      taken: `GET /ai-generations` computes the row's `status`, `reviewedBy` and `reviewedAt`
      for the reading bank from its own case (`confirmed` as drafted, `edited` when the bank
      rewrote it, `draft` otherwise), and nothing shared is written. AUD-S4 in
      `governance/app.md` is reworded to match. Default if you say nothing: it stays this way.

## proposals-kind-instrument-obligation: new instruments and obligations through the queue (2026-09-23, PRO-01, INV-01, INV-03)

- [ ] **Default taken: no citation table.** A new instrument or obligation keeps its sources
      field by field on the proposal (`field_sources`, https links only) and its own source on
      the record (`source_url`, from the proposal's `sourceUrl`). A record's citations read
      from the approving proposal until a citation table is planned. Say so if the re-check
      needs a table of its own in R1.
- [ ] **Default taken: approving a new record does not stamp "last verified".** Approval
      stamps who confirmed it (`verified_origin`, and the confirming agent when an agent did),
      as a new version already does, and leaves `last_verified_at` and `verified_by` to the
      re-verification, which is the one act that says someone checked the source on a date.
      A new record therefore reads as never re-verified until the first monthly check.
- [ ] **Default taken: `update_obligation` and `retire_record` are not built.** No R1
      scenario needs them; a changed duty arrives as `new_obligation_version`.
- [ ] **Default taken: an agent's approval of a new instrument or obligation still waits for
      a person (D-79).** The records carry machine-confirmed provenance already; the
      refusal is lifted with the vocabulary and term provenance package, as planned.
- [ ] **Default taken: a new instrument in the bank's library updates is never cut to the
      footprint.** A new obligation is cut like a new version; an instrument is not a duty,
      so it reaches every bank, as a change to a shared list does.
## watch-regime-required: a run's classification is logged with metadata it reports itself (2026-09-23, D-66, AUD-02, D-39)

Nothing waits for these; each has the default the build took.

- [ ] **A run's classification of a new change is now AI output on the record.** When a key
      registers a new change, its type, flags, scope terms and urgency are written as one
      `scope_suggestion` row in the AI output log under the run that filed it, marked
      `model_metadata_reported_by_agent` exactly as D-66 has it for the "So what?" (AUD-S4's
      producer). bleqq made no model call, so the model and version are the run's own
      account: the ones in the filing's `soWhat` when it carries one, else the model and
      pipeline version the run was opened with, because `createChange` itself has no model
      version field. Default: accepted in R1 as a reporting boundary, as D-66 and D-80. A
      library editor's registration is a person's classification and logs no row, and a
      second sighting logs none because it stores no scope. Say if you want a dedicated
      model version on `createChange` instead of the run's pipeline version.
- [ ] **Every change must name a regime (D-39), and a merge is exempt.** `createChange` for a
      new change and an `updateChange` that replaces `termIds` answer 422 `regime_required`
      with the regime keys. A second sighting of a known `stableKey` adds pages and
      milestones and never touches the stored terms, so it is not held to the rule. The six
      E2E-seeded changes that carried no regime now carry one each, chosen inside the
      footprint of the bank whose case they belong to, so no cached scope verdict moved; the
      one visible difference is that tenant B's feed now shows the AI-mapping change as
      outside its scope, since tenant B does not follow the AI and ICT regime.
## ask-screen: what a reader is told when the model cut an answer off (2026-09-23, SRC-03, AUD-02, D-82)

- [ ] **An Ask answer the model stopped at its length limit (`ASK_MAX_TOKENS`, 1024 tokens)
      now says so on screen.** D-82 left open what the stream tells that reader. The default
      taken: the closing `answer` event carries `stopReason`, the provider's own word exactly
      as the AI log row stores it (`end_turn`, or `max_tokens` when it was cut off; empty when
      no model was asked), and the Ask screen shows "This answer was cut short at its length
      limit. Ask a narrower question for the rest." under an answer that ended at
      `max_tokens`. Every statement sent is still cited either way. Say if you would rather
      the stream stayed silent (only the AI log records it), or the limit were raised
      instead. Default if you say nothing: it stays as built.

## std-journeys: a standard shows only to banks that follow it (2026-09-23, FP-01, FP-02, INV-08, AC-FP3)

- [ ] Default taken (D-85 in `docs/DECISIONS.md`): `seed_e2e` switches the
      ISO/IEC 27001 term on so FP-S16 can follow it through the regulatory scope request;
      the reference seed still files it off, so nothing deployed changes. Say if a journey
      should instead wait until you answer "Legal, before any standard is seeded" above.
- [x] The regulatory scope page's opt-in group with "None followed" (listed among the design
      cards still to be drawn above) is drawn: `design/screens/admin-footprint.html`, state 20.
      New string `footprint.noneFollowed`: "None followed." / "Ingen följs.".


## watch-standards: a standard's term needs a standards body, and publishers are not read (2026-09-23, WAT-07, D-45)

Nothing waits for these; each has the default the build took.

- [ ] **Which publishers no run reads.** `STANDARDS_PUBLISHER_HOSTS` defaults to every
      standards publisher whose terms were read on 2026-09-19 (iso.org, iec.ch, sis.se,
      ds.dk, standard.no, sfs.fi, pcisecuritystandards.org; not iaf.nu, which publishes no
      standard's text). A source registered on one of them, or of the `standards_body`
      kind, gets its automated checks switched off, and a run's check of it answers 422
      `source_inactive`. Default: out of the box bleqq reads no publisher. When a lawyer
      clears a publisher, take its host off the list in that environment.
- [ ] **ISO/IEC 27001 is now seeded active on a new database only.** The watch door refuses
      a standard's term on a change whose authority is not a standards body
      (`standard_term_only_on_standards`), which was the reason the term was held. The
      seed creates terms and never updates them, so a database seeded before this keeps
      the term inactive until a vocabulary change switches it on. Default: left to you, since
      switching it on in a deployed library is a library decision. The regulatory scope
      page's "None followed" wording lands with std-journeys in the same wave.
- [ ] **`licensed_text` has nothing to refuse.** No page bleqq stores keeps a snapshot, so
      a body that sends one is refused by the schema (`validation_error`) like any field it
      does not name. WAT-S11's step now says that. Say if you want a dedicated code.

## ask-standard-no-answer: Ask answers nothing about a standard (2026-09-23, D-81, SRC-S12)

- [ ] **Ask now answers "no answer" to any question whose only support is a standard's
      conformance duty** (D-81): the library holds no clause text, so a model given the duty
      could only answer about a control from memory. Search still finds the duty. Nothing to
      do unless you want Ask to answer questions about conformance itself one day. Worth
      knowing: the evaluation row that gates this (`r-en-17`) asks about an invented
      standard, and the sample library holds no standard until `f03-T35` adds the first one,
      so until then the row scores right against any retriever and proves the harness path,
      not the filter; `test_src_s12` proves the filter over an invented standard of its own.
      Default if you say nothing: stays as built.

## r1-int-w23: the wave 2 and 3 integration (2026-09-23, D-84 to D-87, H16, FP-04, AGT-01)

Forty-five cloud branches are merged on `claude/r1-int-w23`. Nothing blocks; one default
was taken, and three statuses moved because the merged code earns them.

- [ ] **The evaluation set has a library door of its own (D-87).** The H16 census counts
      every shared row of a library-zone app, and `eval_question` and `eval_run` (search
      0002) are in the search app. They are platform rows no proposal carries, so the two
      remedies the census names did not fit: a `LibraryModel` would put a console write
      behind a proposal, and the seed door would let a console write open every inventory
      table. Search 0003 gives them the trigger with a door named `eval`, opened only by
      `create_question()` and `record_run()`. Default if you say nothing: the door stays.
      The alternative is moving the two tables out of the search app.
- [ ] **A merge approval opens the watch door for the watch rows it moves (D-87).**
      `watch/write.py`'s `repoint()` now names the watch door to the database inside the
      proposal door, as `index_write()` does for a rebuild. Default: it stays.
- FP-04 and AGT-01 read `built`: every FP-04 scenario (FP-S8 to FP-S15) and every AGT-01
  scenario (AGT-S1, AGT-S2, AGT-S10, AGT-S15) is un-skipped and green over the merged
  branch.

## security-review-c3-f03: chunk 3 and the 0.3 features, reviewed (2026-09-23)

Recorded in `docs/security/CHUNK3_F03_REVIEW_2026-09-23.md`. Nothing blocks and nothing
needs a decision.

- H16 is built (ADR 0058, D-83) and holds as reviewed: no chunk 14 cut to accept. Its
  proofs cover all twelve proposal kinds and every module that opens the watch door; the
  per-function refinement is HARDENING H30.
- One medium finding waits as a named fix task, `merge-moved-ids` (H23): a vocabulary
  merge's audit row counts the records it moved but does not name them. Default: it is
  built with the next batch that owns `proposals/apply.py`.
## security-review-c7: the chunk 7 security review (2026-09-23, D-07, SRC-01, SRC-03)

- [ ] **May a bank's search text reach the embedder and the reranker?** D-07 says the Ask
      question is the only text of a bank's that we send to a model; a hybrid search sends
      what a reader types to the embedder and the reranker too, and so does a bank's own
      key through `POST /search/similar`. The chunk 7 plan made that conditional on your
      approval of the embedder (D-09). Since this review both are under the bank's AI
      switch (D-88): off, the search reads by words alone. Default if you say nothing: with
      the switch on, the query reaches the contracted EU embedder and reranker, and D-07's
      wording gains "and the search query, for retrieval only, under the same switch".
      The alternative is keyword-only search for every bank.

## r1-close-and-readiness: chunks 6 and 7, confirmed by default (2026-09-24)

Defaults taken when the chunks were built; nothing waits on them. Say so if one should change.

- [ ] **Chunk 6: who receives the weekly briefing mail.** Until COL-02's notification
      preferences exist (chunk 10), every active member holding `watch.read` in the bank
      (`home/tasks._recipients`). Confirm, or name a narrower group.
- [ ] **Chunk 6: a confirmed "So what?" travels in that mail, a draft never does.** The lead
      item's "So what?" is in the mail only once a person has confirmed it (WAT-05); an agent's
      draft leaves the line out (`home/mail.py`). Confirm that the confirmed text may leave the
      app by mail.
- [ ] **Chunk 6: Today's standing and the roadmap's own deadlines arrive in chunk 8.** HOM-01
      is `built` without the compliance standing panel, and HOM-03 stays `in_progress`: the
      roadmap shows regulatory dates only, and a bank's own deadlines join with the register and
      the cases (chunks 8 and 9). Confirm that is acceptable for the first test deploy.
- [ ] **Chunk 7: the regulatory scope applies to search.** FP-03 lists the feed, inventory,
      roadmap, briefing and reports, not search; search applies the scope by default with an
      "Outside our scope" switch, as `design/screens/tenant-search.html` draws it, so J-6 is not
      undone by a search. Confirm.
- [ ] **Chunk 7: a standard's question is refused in Ask.** Ask answers "no answer" to a
      question whose only support is a standard's record (D-81, "ask-standard-no-answer" above),
      so no standard's text is restated by a model. Confirm.

The chunk 7 cost-and-approval half of `k-anthropic` and the unrecorded retrieval track are the
D-07 and D-09 items at the top of this file. q-feed-token's answer stands as taken (D-52: the
token stays in the address, which is revocable, and the access log never writes it).

## The public page needs two brand decisions (2026-09-21)

The public page is designed and sits in `design/public/` (`index.html` opens in
a browser, `README.md` is the design note). Two of its choices are yours,
because they add to the brand rather than apply it. Defaults taken so the
design could be finished; say the word and the file changes in one block.

- [x] **A display serif.** Answered 2026-09-24: you approved the design as it
      stands ("I like this design, create this as a public page"), so Libre
      Caslon is in, on public pages only. `design/brand/README.md` names Hanken Grotesk and
      Noto Sans Mono and nothing else. The page sets its headlines in Libre
      Caslon Display, with Libre Caslon Text for the lede and record titles,
      because the brief asked for a page that feels like an old legal
      instrument and a grotesque cannot carry that. Both are SIL OFL, checked
      in `google/fonts` (`ofl/librecaslondisplay`, `ofl/librecaslontext`), so
      they self-host on the same terms as the other two. Default if you say
      nothing: Libre Caslon stays, on public pages only, and never behind
      auth. Decline and the page runs on Hanken Grotesk at the same scale.
- [x] **The plate headline size.** Answered 2026-09-24 with the design: the
      clamp stays, and `foundations.md` now records it. `design/system/foundations.md` sets `hero`
      at 36 / 40 and marks it "public pages only". That size was set for a
      grotesque; the same optical size in a serif reads a step smaller, so the
      page's headline runs from 36 px to 60 px with the viewport. Default if
      you say nothing: the clamp stays. Say so and it caps at 36 px, which
      makes the top of the page much quieter.
- [x] The footer carries `org. no. [to be set]`, and Terms, Privacy and
      Sub-processors link to the assurance section until those pages exist.
      Resolved in the build: the live page carries neither the number nor the
      placeholder links.

## The public page is built; three things before it faces the world (2026-09-24)

The page is in the app at `/welcome`. As you asked on 2026-09-24, it is where
a person without a session ends up: signing out, a session that timed out or
was revoked, or a first visit to any address. The sign-in page has a way back
to it, and sign-out revokes the session on the server so neither token works
again (proved by replaying the old refresh cookie in `public.journey.spec.ts`).

- [ ] **Set `NEXT_PUBLIC_SUPPORT_CONTACT`** on the web service, an email
      address. Until then "Write to us" is hidden and the invitation section
      says only that a bank's administrator sends the invitation.
- [ ] **Confirm two claims before the page is public.** The source entry (§ 5 until
      2026-11-11) names authorities per jurisdiction (Finanstilsynet, Lovdata, Finanssivalvonta, Finlex,
      EIOPA, the ECB and others) that neither the PRD nor the configured
      sources name yet; the PRD commits only to Swedish, Danish, Norwegian,
      Finnish and EU sources. The assurance entry's "Leaving" and "The assurance pack" (§ 6 until
      2026-11-11) describe tenant
      exit and the assurance pack, which are R3 (chunks 12 and 14, pending).
      The copy is as you approved it; say which to soften and the catalog
      changes in one file.
- [ ] **An idle session is found out at the next action, not on its own.**
      The server ends a session after `SESSION_IDLE_MINUTES_DEFAULT` (30)
      minutes without a refresh; the app learns it at the person's next click
      and goes to the public page then. A tab left open keeps showing what it
      showed until someone touches it. Default if you say nothing: it stays so.
      The alternative is a timer in the app that signs out on its own after the
      same number of idle minutes, which needs `GET /me` to carry the limit so
      it is not configured twice.
- [ ] **Sign-out on a dead connection.** If the sign-out request cannot reach
      the server, the app still forgets its token and leaves for the public
      page, but the server session lives until it idles out, and the refresh
      cookie (which only the server can clear) could sign the browser back in
      before then. That is how it was built in chunk 1 ("whatever the server
      answered"). Say if you would rather the app stay put and say the
      sign-out did not go through.
- [x] **Read the Swedish copy** in `frontend/src/messages/public/sv.json`. Answered
      2026-11-11 with the Lexicon direction (D-130): the Swedish is written for a Swedish
      reader, and förteckning and attestera replace inventarie and godkännande in every catalog.

## r2-spec-d89: the bank's own regulations (PRD 0.7, 2026-09-25)

- [x] **D-89: confirm PRD 0.7's OWN group.** Non-blocking: chunk 11 builds it on the
      defaults in D-91 and ADR 0059 (design: `docs/plans/briefs/SCOPE_ITEMS.md`). A scope
      item is added through the regulatory scope request with four eyes and a passkey, and
      no agent or key writes one. The bank's own agent files what it finds as proposals only
      through its runner, and a person holding `private_records.approve` decides each one
      with a passkey. Three details are yours to overrule:
      1. **What reaches the model.** Default: only the item's jurisdiction and regime keys
         and the public pages it fetches, never the name the bank typed (D-07 and D-32 stay
         open). Say if the name may reach the bank's own agent.
      2. **What a control inventory is (OWN-05).** Default: a linked internal item of the
         control kind (REG-05) with the fields REG-05 gives it. Say if a control needs more
         (an owner, a test, a frequency).
      3. **Who confirms a bank's own record.** Default: a person, always; an agent never
         confirms one, unlike the shared library (D-62). Say if a bank may switch on a
         confirming agent for its own queue. **Answered (Alex, 2026-09-25): 1 as D-98 (the typed name may reach the bank's own agent, guarded), 2 as D-99, 3 default taken.**

## x-hardening-proposals: a correction now names its source (2026-09-25, H35, D-103)

- [ ] **The console's correction form gained one field.** A reviewer who changes a
      proposal's wording, date or scope before approving now gives "Source of your
      correction", the link or provision they read the new value in; the server refuses a
      changed value without one (security-review-c4 L5). The design card
      (`design/screens/console-queue.html`) shows no such field, so it was added in the
      form's existing style below the scope. Default if you say nothing: it stays. The
      proposer's replaced source is kept in the approval's audit row, not beside the
      reviewer's on the queue screen; say if the queue should show both (a column on
      `proposal`, D-103).
- [ ] **The confirming agent's next version should name its correction's source.**
      `backend/agents/library-confirmer/v2/prompt.md` says a correction goes through
      `payloadOverrides` and does not mention `fieldSources`; a shipped version is never
      edited, so it stays. Until a v3 says "name in `fieldSources` the page you read each
      changed value in", an agent's correction without one answers 422 `source_missing`
      and applies nothing (fails safe; it can still approve as proposed or reject).
      Default if you say nothing: v3 carries that line when the confirmer next changes.

## R2 wave 2 integration: one CodeQL finding needs your triage (2026-09-25)

- [x] **CodeQL `py/clear-text-storage-sensitive-data` at `backend/apps/identity/session_logic.py`
      `set_refresh_cookie` (fingerprint `a6ba8ac839efa77d:1`).** CodeQL now reports the refresh
      token written into its cookie. That write is the session design (D-06, ADR 0006): the
      cookie is HttpOnly, Secure, SameSite=Strict and scoped to the auth path, the token is a
      random 256-bit secret the database keeps only as a hash, and it rotates on every refresh
      with replay detection (ID-S9). The same flow is on main unreported; CodeQL sees it since
      `c11-session-policy` (ID-08) made the cookie's lifetime follow the session's absolute
      end, whose test builds a concrete `HttpResponse`. The integration did not accept it on
      its own: an entry in `.github/codeql-accepted.json` is yours to add or refuse. Until
      then the CodeQL python gate is red and `claude/r2-int-w2-done` is not pushed.
      (Default proposed: accept with that reason, acceptedBy you.) **Answered 2026-09-25: Alex accepted it; the entry is in `.github/codeql-accepted.json`.**

## c8-mywork-service: how long a linked change stays on My work (2026-09-25, HOM-05, D-25, D-97)

- [ ] **A confirmed link keeps its change under "Changes on your items" while the
      case is open.** D-25 puts the 14-day window (`MY_WORK_AWARE_DAYS`) on new
      obligation versions; it says nothing about how long a linked change stays, so
      the default taken is: for as long as the bank's case on it is open, unless its
      key date brings it into "Due soon" first. Default if you say nothing: it stays
      so. The alternative is the same 14 days from the day the link was confirmed,
      after which the change drops off My work while the case is still open.

## c9-signoff: evidence can leave a case while it waits for sign-off (2026-09-25)

- [ ] **Should the approval re-check the evidence, or should evidence lock?** A sign-off
      request needs no open action and one piece of evidence the scanner passed. While
      the case waits, the actions lock (`c9-actions`, `actions_locked`), but nothing in
      the plan locks the evidence: `removeEvidence` only sets `removed_at`, and a rescan
      could mark a file infected. The approval then closes a case whose evidence is gone,
      because the fixed guard on `signoff → closed` checks only the second person.
      Default taken: no change, since the guards are fixed (CLAUDE.md section 5) and this
      package does not own `state.py` or `evidence.py`. Two ways out: (a) `c9-evidence-b`
      refuses `removeEvidence` with 409 `actions_locked`-style `evidence_locked` while
      the case is in `signoff`, which mirrors the actions lock; or (b) the
      `signoff → closed` edge also carries the `no_open_action` and `clean_evidence`
      guards. The first keeps the state machine as designed; say which.

## c10-reminders-core: triage reminders and the delegation hop, defaults taken (2026-09-25, COL-02, TEN-04)

Built by default; nothing waits on you. Say if any should change.

- [ ] **Who is reminded about a case awaiting triage.** Every active member whose
      roles hold `cases.triage`, since a new case has no owner yet. Default: so.
- [ ] **An overdue triage is reminded once.** The morning after its due time
      passes, not every day after; escalation is what follows it. Default: so.
- [ ] **The absent person's switch decides.** A reminder routed to a delegate
      follows the absent person's own `reminders` switch, because it is their
      notice; the delegate's switch is not read. Default: so.
- [ ] **A delegate already told for themself gets one notice.** It carries no
      "on behalf of", so they are not told twice about one record. Default: so.
- [ ] **The mail does not yet say on whose behalf it came.** The notification
      row names the absent person; the mail wording is the mail catalog's to add.
- [ ] **A missed beat hour skips that day.** If the worker's beat is down for
      the whole hour a bank's clock reads `REMINDER_SEND_HOUR`, that day's
      reminders are not sent, and an overdue triage that fell in that window is
      not reminded (escalation still follows). Also keep the hour off 02 to 03,
      which a daylight saving change skips or repeats. Default: accepted for R2;
      a "reminded through" stamp per bank would close it.
- [ ] **A mail the relay refused is not retried by the next day's run.** Its
      `email_message` row stays `failed`, and the notification is in the inbox.
      Default: so.
- [ ] **Several absent people sharing one delegate give the delegate one notice**
      per record, naming the first of them. Default: so.
- [ ] **The 403 proof uses a case write, not the sign-off route.** Chunk 9's
      approve route does not exist on this base yet; `c10-out-of-office` or the
      sign-off package should repeat the proof there.

## c11-definitions-platform: publishing bleqq's agent versions, their settings and runs (2026-09-25, AGT-03, ADM-02, AGT-06)

**Answered by Alex on 2026-09-25 (D-102, ADR 0062): "Platform config".** The question was
how the console may write an agent definition, while `agent` and `agent_version` read as
library rows that only a proposal's approval may reach.

- [x] **How may the console write an agent definition?** Agent definitions, agent versions
      and platform agent settings are platform configuration, not library rows. The console
      writes them directly through `agents/seeds/console.py`, behind
      `agent_definitions.manage`, a fresh passkey and a person's session, with one audit row
      carrying no tenant and the assertion. The library fence names the three in one
      platform-configuration list (`PlatformConfigurationGuard`) and still refuses every
      other model, route, proposal kind and watch module. CLAUDE.md section 5 gains no
      exception line. Built by `c11-agent-config-platform`; AGT-S4 is green.

Defaults taken; nothing waits on them.

- [ ] **A bank's run log no longer lists bleqq's runs.** `GET /agent-runs` from a bank's
      session returns its own runs only; the console reads bleqq's with
      `GET /console/agent-runs` (the default "no prompts, tools, budgets, run rows or costs"
      under "What may a bank see of bleqq's watch?"). What a bank sees of bleqq's watch is
      `GET /agents/platform`. Row-level security still lets a bank read a library run; the
      narrowing is the read's. `c11-run-history` (same wave) owns that read and may have
      taken the other reading ("platform runs never carry cost to a bank"); the integrator
      keeps this one.
- [ ] **A run opens on the newest version still published.** When every version is
      retired a run is refused with 409 `no_published_version`.

## c11-run-history: what a bank reads of its runs and of bleqq's watch (2026-09-25, AGT-03, AGT-04)

Nothing waits for these; each has the default the build took.

- [ ] **A bank's run history holds its own runs only.** `GET /agent-runs` in a bank's session
      no longer lists bleqq's library runs: they reach a bank as watch items and proposals, so
      no platform cost, token count or model is on a bank's page (the default you took on what
      a bank sees of bleqq's watch). The console still reads the library's runs. Default:
      naming another bank's agent in `tenantAgentId` matches no run, as the published contract
      says, rather than the 404 the chunk 11 brief named; say if you want the 404.
- [ ] **bleqq's agents have no display name of their own.** `GET /agents/platform` returns the
      agent's key as `name` and its definition's description as `purpose`; the screen renders
      the words from its catalog by key. `nextRunAt` is one cadence after the last start, now
      when an agent never ran or is overdue, and null for a manual one. Say if you want a
      name column on the definition instead.

## c11-proposal-batches-decide: deciding a batch row by row (2026-09-25, PRO-04, D-107)

- [ ] **Who decides a re-tag batch an agent files.** Built: a second person holding
      `proposals.review`, with a passkey, and never the proposer. An agent reviewer is
      refused (409 `person_review_required`) and no API key reaches the route. Default if you
      say nothing: it stays person-only.
- [ ] **A large batch is slow to approve.** Each approved row re-indexes its obligation in the
      same transaction, about 25 ms a row, so approving a full batch of 100 takes a couple of
      seconds, over the 250 ms budget (a logged warning, not an error). Default if you say
      nothing: it stays in one transaction, as PRO-02 asks; a background job is the change if
      it is felt.

## c11-fe-console-batch-retag: the batch review screen and the console re-tag (2026-09-25, PRO-04, AGT-05)

- [ ] **The batch result links to no audit entry.** The card draws "Open the audit entry" on
      a decided batch, but the only audit read, `GET /audit-events`, is a bank's: a platform
      session reads nothing there, and no console audit screen exists. Default taken: the
      result shows how many records changed and how many did not, who decided and when, and
      no link. Say if the console should get a read of the library zone's audit rows (a
      platform route and screen, not a chunk 11 package today); the link then points at the
      batch's entry.
- [ ] **A re-tag request is sent as one sentence.** `POST /console/research-requests` takes a
      free-text `topic`, so the form joins the change, the term (label and `dimension:key`),
      which obligations and why into one sentence for bleqq's agent, and does not send the
      card's "Source" field, which the request has no place for. Default if you say
      nothing: it stays; structured fields would be a contract change in
      `c11-research-requests`.
- [ ] **The console follows its re-tag through a new status read.** The brief named
      `GET /research-requests/{requestId}`, a bank's route behind `agents.manage` and a
      tenant, which a console session can never reach. `GET /console/research-requests/{requestId}`
      behind `proposals.review` is declared instead, with `batchProposalId` on every
      research request; it answers 501 until `c11-research-requests` fills it.

## acc-principal-guard: how an agent access credential is fenced (2026-09-25, ACC-03, ACC-09)

Built on these defaults; each stays yours to overrule.

- [ ] **A token whose person loses a permission is refused, not revoked.** A personal
      access token stops on the next request when its person is deactivated, leaves
      the bank, or loses the permission behind any one of its scopes (`library.read`,
      `search.use`, `roadmap.read`, `register.read`); it is refused whole rather than
      narrowed. It is a check on every request, so if the person gets the permission
      back the token works again until it expires. Default: so. The alternative is to
      stamp the token revoked the first time the check fails.
- [ ] **A session-only route answers a key or token with the fence's 403.** A key of
      an agent access entry or a token that reaches a write or a step-up route which
      takes only a person's session is answered 403 `read_only_credential` or
      `step_up_required`, not 401, so every such route answers the same way whichever
      auth it takes. A read it cannot use still answers 401.
- [ ] **The rate-limit log.** Over `AGENT_ACCESS_RATE_PER_MINUTE` a credential gets 429,
      and the first refusal of each minute writes one `credential_rate_limited` row in
      the security log, not one per refused request, so a runaway agent cannot flood
      the log.

## acc-scope-and-reach: an entry's scope and tenant reach, answered by default (2026-09-25, ACC-02, ACC-08, D-70, D-72)

- [ ] Default taken: an opt-in dimension keeps its rule inside an entry's scope too. The
      second pass is FP-01 unchanged against the entry's terms, so an entry narrowed to
      Trading sees a standard's records (ISO/IEC 27001) only when a Trading product names
      that standard. Say if a narrowed entry should instead inherit every standard the bank
      follows.
- [ ] Default taken: a department brings its own products and those of every active unit
      below it; a deactivated unit cuts its branch, and a retired product derives nothing.
      An entry that names departments or products deriving no term reads nothing
      (`entry_scope_empty`), and an entry the session cannot see, or one revoked, fails
      closed the same way rather than reading the whole footprint.
- [ ] Default taken: rejecting a reach request needs a passkey step-up like approving it,
      and a reach request is never withdrawn (the requester's colleague rejects it).
      Switching reach off needs one person and a step-up; on again takes a new request and
      a second person. `GET /tenant/reach` is readable with `security.manage` alone.

## c9-fe-signoff-casefile: Request sign-off is disabled until the server says it can be asked for (2026-09-25)

- [ ] **Disabled or enabled?** The design card leaves Request sign-off enabled and shows the
      409 `open_actions` or `evidence_missing` under it; the package's acceptance says it
      is disabled from `canRequestSignoff`, with the reason read off `openActionCount`.
      Default taken: the acceptance. The button is disabled with its reason, and the two
      409s, with the count from the server's answer, show only when the page was read
      before the case changed. CAS-S8's journey (`@e2e`, not this package's) says "the
      owner chooses Request sign-off" and receives the 409: with this default the journey
      shows the disabled button and its reason instead, and proves the 409 in
      `tests_scenarios.py`. Say if the card should win.

## c10-out-of-office: a member's absence with a delegate, defaults taken (2026-09-25, TEN-04, COL-02)

Built by default; nothing waits on you. Say if any should change.

- [ ] **Which approve permission the delegate needs.** Every four-eyes approve permission
      (`footprint.approve`, `cases.signoff`, `risk.accept.approve`) the absent person holds;
      a person who holds none may name any active member. Default: so.
- [ ] **One absence at a time, changed by ending it.** A new absence while one is open
      answers 409 `already_delegated`, so moving the last day or the delegate means ending
      the absence first (both fields null) and setting a new one. Default: so.
- [ ] **A delegate's sign-off names whom it was for.** The approval's audit row gains
      `onBehalfOf`, the absent approvers holding `cases.signoff` who name that delegate
      through the bank's today, the requester left out. The delegate still approves under
      their own `cases.signoff`; nothing is granted. Default: so.
- [ ] **A delegate who holds `cases.signoff` is told once, unstamped.** Since the delegate
      must hold the absent approver's approve permissions, a sign-off request already reaches
      them on their own account, and `c10-reminders-core`'s rule gives them one row without
      "on behalf of". Reminders for kinds the delegate is not a candidate for carry the stamp.

## c10-fe-notifications: a case notification cannot link to its case yet (2026-09-25, COL-02)

The inbox links an obligation's notification to `/inventory/obligations/{id}` and a change's to
`/watch/{id}`. A notification about a case (`change_case`) carries the case's own id, while every
case screen is addressed by its change (CHUNK9 ruling 1, no `/cases/{caseId}` route), so the screen
cannot build the link. Default taken: the case's title lists without a link, never a link that would
always land on Not found. Needs a choice before COL-S1's journey ("Erik finds the notification with a
link back to the case"): either `notify()` names a case by its change (`subject_type` `change`, the
change id), or the notification gains the change id, or the frontend adds a `/cases/{caseId}` page that
redirects to its change. The second keeps the case's own read check (`cases.read`) on the row.

## c11-fe-admin-agents: the bank's agents page (2026-09-25, AGT-03, AGT-04, AGT-05, ADM-01)

Nothing waits for these; each has the default the build took.

- [ ] **A bank cannot list the definitions it may add.** `GET /agent-definitions` is the
      console's (`agent_definitions.manage`), and no route lists the tenant-scoped ones to a
      bank. Default: "Add an agent" offers the two tenant-scoped definitions bleqq ships
      (`tenant-source-watch` as "Source checker", `scope-researcher` as "Scope research"),
      named in the `admin-agents` catalog; the server refuses any other key with
      `unknown_key`, which the page renders. Say if you want a bank-facing list route, so a
      newly published definition shows without a frontend change.
- [ ] **No name or version on a bank's agent.** The card draws "Name: ours to recognise it
      by" and a version pill, but `TenantAgentOut` carries neither. Default: an agent is named
      by its definition and shows no version pill; each run names nothing of its version on
      the bank's page either. Say if a bank should name its agents.
- [ ] **Run now, Pause, Resume, Stop run and research requests still answer 501.** The page
      draws them against the published contract; `c11-tenant-controls-cap` and
      `c11-research-requests` (wave 5) fill the routes. The research panel shows only once the
      bank has an agent of its own.

## acc-entries-and-log: entries, their keys and the access log, answered by default (2026-09-25, ACC-01, ACC-03, ACC-08)

- [ ] Default taken: a call an agent access credential makes is logged whatever its answer,
      a refused write or step-up with its 403 included, but a call refused for its rate is
      not: the security log already keeps one `credential_rate_limited` row a minute for it,
      and a runaway agent must not flood the access log. A call on a revoked or expired
      credential is refused before it is anyone's call and is not logged either.
- [ ] Default taken: a filter is logged as its name, and its value only when the value is a
      key (a stable key, a vocabulary key, a UUID, a date, a number). `q`, `query`, `text`,
      `description`, `topic` and `question` keep their name alone, so the log shows that an
      agent searched, never for what.
- [ ] Default taken: the log is read on the entry (`GET /agent-access/{entryId}/calls`) under
      `agent_access.manage`, like the entry itself. Say if an auditor holding `audit.read`
      should read it too.
- [ ] Default taken: a key sent with no expiry lives `AGENT_ACCESS_KEY_MAX_DAYS` (90); a
      later one is refused (`expiry_too_late`). Revoking an entry twice answers 409
      `invalid_transition`; revoking one key twice is a safe retry.

## acc-mcp-transport: the MCP server's transport (2026-09-25, ACC-05)

Built on these defaults; each stays yours to overrule.

- [ ] **Both protocol eras, statelessly.** The plan named `initialize` and `ping`, which
      the current MCP revision (2026-07-28, fetched today) removed along with sessions:
      every request now carries its version in `params._meta`, and `server/discover`
      replaces the handshake. `POST /mcp` serves both: 2026-07-28 (`server/discover`,
      `tools/list`) and 2025-11-25 and 2025-06-18 (`initialize`, `ping`, `tools/list`),
      never minting a session in either. Default: so, because most agent clients still
      speak 2025-11-25. The alternative is to drop the earlier revisions.
- [ ] **The register tool follows the entry's half of reach only, for now.** It is
      offered to a credential holding `tenant:read` whose entry has tenant reach on. The
      bank's own switch (`tenant_reach_on`, acc-scope-and-reach) was not on this branch's
      base, so the tool list does not read it yet; the register route checks both on
      every call (acc-register-read), so a listed tool still answers 403
      `tenant_reach_off` with the switch off. The integrator adds the switch to
      `apps/integrations/mcp.py:reaches_register` once both are merged.
- [ ] **Only agent access credentials.** A bank's other keys and bleqq's own agent keys
      answer 403 `agent_access_only` on `/mcp`; they keep the REST API.
- [ ] **No caching of the tool list.** `ttlMs` is 0 and `cacheScope` `private`, because
      reach can be switched off at any moment and the list must follow it at once.

## d89-scope-items-model: what a scope item row holds (2026-09-25, OWN-01, D-91)

- [ ] Default taken: a scope item names one jurisdiction, one regime term and one public
      https address, as the package's acceptance says; PRD OWN-01 speaks of terms and
      addresses in the plural. A bank that needs more asks for a second item. Say if one item
      should carry several of each (a join table per list, no other change).
- [ ] Default taken: the item row is written with the request that asks for it, as
      `requested`, so the approver sees exactly what they approve; it is `in_scope` only after
      the second person's passkey approval, and `declined` if the request is rejected or
      withdrawn. No key and no agent writes one either way.

## c11-agent-config-platform: agent definitions as platform configuration (2026-09-25, AGT-03, D-102)

Defaults taken; nothing waits on them.

- [ ] **The console keeps the database's `seed` door.** The three console writers open the
      same door as the reference seed, which the database accepts on every inventory table,
      because a door of their own would change the database trigger, the door lint and the
      library database guard, none of them this package's. What keeps the writers to agent
      rows is the fence: `agents/seeds/console.py` may name no library model but `Agent`
      and `AgentVersion`, and only the three console routes reach it. Default: keep it so.
      The alternative is a `platform_config` door accepted only by `agent` and
      `agent_version`, a small hardening for a later package.
- [ ] **The AGT-S4 journey stays `fixme`.** The integration scenario is green; the console
      screen that publishes and retires a version is not built yet, and its journey belongs
      to the package that builds it.

## c8-ui-support-console: what a support session can open in the browser (2026-09-25, TEN-06)

- [ ] **A support session has no tenant screens yet.** Enter on `/console/support-access`
      opens the support session and the screen then shows the read-only banner, the bank
      and the end of the window, and Leave. It opens no tenant screen, because every one
      of them starts with `GET /me`, which is not on the support session's route list
      (`SUPPORT_READ_ROUTES`, `apps/shared/routes.py`), so it answers 403
      `support_read_only`; the banner is also not yet mounted in the tenant shell. TEN-S6
      proves the reads, the logged `support_access.read` rows, the 403 on a write and the
      401 after a revoke with that session's own requests. Default if you say nothing: a
      later package adds `GET /me` (the platform person's own profile and the bank's name,
      nothing of its members) to the list under `tests_support_routes.py`'s review and
      mounts the banner, so the allowed reads open in the tenant screens.
- [ ] **The console's own list was built here.** `GET /console/support-access`
      (`c8-support-access-console-list` in `CHUNK8_TASKS.md`) was in no R2 wave and still
      answered 501, which the screen needs, so this package built it on that brief:
      the own-grants policy, no bank active, the bank by name, no member ever named.

## c8-ui-home-register: where Today's standing lines lead (2026-09-25, HOM-01, HOM-03)

- [ ] **Each compliance category opens the inventory through one status key.** `GET /home`
      counts per fixed category, but the inventory filters by one status key
      (`complianceStatus`, c8-inventory-overlay). Default taken: a category's line opens
      `/inventory?applicability=applies&complianceStatus=<key>` with the bank's system
      status of that category (or the first it added, if the system row was retired). A
      bank that adds a second status under a category sees the obligations in the system
      one only. The alternative is a category filter on `GET /obligations`, a contract
      change for another package.
- [ ] **The open gaps open the whole gap list.** The count is gaps open or in
      remediation, and `/gaps` filters by one status key, so "See the gaps" opens `/gaps`
      unfiltered rather than a list that would hold fewer gaps than the count said.
      Default if you say nothing: it stays so; a two-status filter on `/gaps` would make
      it exact.
## c9-e2e-signoff-j3: the sign-off journeys and J-3 (2026-09-25)

- [ ] **The feed's "In progress" tab lists assigned cases only.** It asks `GET /changes`
      for `tab=assigned`, and the API filters one category, so a case being assessed,
      implemented or waiting for sign-off is on no tab of the feed (the card's In progress
      tab shows "Assessment in progress"). Default taken: not fixed here, which would widen
      a journey package into the feed's API; the sign-off journeys and J-3 open the change
      from Search, which finds every registered change by title. Proposed fix, for the
      feed's owner: an `in_progress` value of `tab` covering `assigned`, `assessing`,
      `implementing` and `signoff`, which the tab then sends.
- [ ] **CAS-S8 reaches its two 409s from a second tab.** With Request sign-off disabled
      until `canRequestSignoff` (c9-fe-signoff-casefile's default above), the journey
      makes the case ready in one tab, opens a second tab, takes the first back to one
      open action and no evidence, and the stale tab asks: `open_actions`, then, with the
      action completed, `evidence_missing`. If the card wins, the journey can ask from one tab.
- [ ] **CAS-S10's teardown cannot return a signed-off case to waiting.** Closed is final
      and nothing moves it back, so every step settles on the state it finds: a retry after
      the approval proves the audit row and the obligation on the closed case.
## c10-producers: participation and linked-change notices, defaults taken (2026-09-25, COL-02, COL-04, HOM-05, D-97)

Built by default; nothing waits on you. Say if any should change.

- [ ] **An agent-confirmed link notifies people (D-97).** A link confirmed by an agent of
      another definition tells the people involved exactly as a person's confirmation does.
      Default: so, pending your answer on D-97; if only person-confirmed links should count,
      the handler reads the confirmation's `confirmedOrigin` and stops there.
- [ ] **Who is "involved" in an obligation.** The people My work counts: the register
      entry's first-line owner and owning team, the owners and owning teams of its rows per
      legal entity, and its live participants, people and teams; a team reaches its members.
      Case participants are not told about the obligation. Default: so.
- [ ] **Both notices stay in the product.** `participant_added` and `involved_item_changed`
      send no mail, like every kind but the reminders, the escalation and the digest.
      Default: so.
- [ ] **Adding yourself tells nobody, and a confirmation naming two of your obligations
      tells you twice** (once per register entry). Default: so.
## c10-fe-prefs-and-ooo: the notification switches and the out-of-office screen, defaults taken (2026-09-25, COL-02, TEN-04)

Built by default; nothing waits on you. Say if any should change.

- [ ] **A switch saves the whole set.** Each change sends all five switches with the one
      flipped (the package's acceptance), where the card says "that one key"; the server
      takes either. Default: the whole set.
- [ ] **The delegate's "You are standing in for" view (card block 7) is not built.** No
      route names whom a member stands in for, and a notification does not yet carry
      `onBehalfOf` in its API shape, so the inbox cannot say "For Anna Nilsson, who is
      away" either. Both need a backend field first. Default: left out until then.
- [ ] **The delegate picker lists names only.** `GET /reference/people` answers ids and
      names by design, so the card's role and team line under each name is not shown.
      The caller is left out of the list; the server refuses a delegate who cannot approve
      and the screen says so under the field. Default: so.
## c11-tenant-controls-cap: run now, pause, resume, stop, and the cap mid-run (2026-09-25, AGT-04, AGT-06)

Defaults taken; nothing waits on them.

- [ ] **Run now with AI off answers 422 `feature_off`, not 403.** The chunk 11 brief named 403
      for the control and 422 for the scheduler's opener; run now opens through that one
      opener (`tasks.open_tenant_run`), so it answers what the opener answers. Ask keeps its
      403. Say if the control should answer 403.
- [ ] **Resuming is allowed while the month's cap is reached.** The agent is paused again by
      the cap, with a notification, when its next run is due, rather than refused on resume.
      Default: keep it, so a person can always undo their own pause.
- [ ] **The cap stops a run mid-way only when the spend passes it.** A runner event that takes
      the month's spend above the cap stops the run and pauses the agent; one that reaches it
      exactly does not, the same line `at_cap` draws for a new run. A run whose final event
      passes the cap is not reopened to be stopped; the next due run finds the cap reached.
- [ ] **The AGT-S6 journey switches tenant B's AI off, not tenant A's.** A bank's switch is the
      whole bank's, and tenant A's Ask journeys run in parallel. The cap half stays tenant A's.
      The AGT-S5 journey narrows the scope to Sweden, because the screen offers only the bank's
      own markets (Sweden and Denmark in the seed); the integration test narrows to SE and FI.
## c11-research-requests: research requests and the console's re-tag (2026-09-27, AGT-05, PRO-04, D-98)

Defaults taken; nothing waits on them.

- [ ] **A request is refused at the cap, not before it.** A research request is refused when
      the bank has set no cap or this month's spend has reached it (`budget.at_cap`, as the
      brief says "a bank at its cap"), while the scheduler and run now also refuse a run
      whose `AGENT_RUN_BUDGET_LIMIT` would not fit under what is left. The run still carries
      that limit. Default: keep it; the alternative is the stricter rule for requests too.
- [ ] **A web address is fetched while the request is made.** `check_url` fetches the page
      in the request itself (at most `RESEARCH_URL_TIMEOUT_SECONDS` per connection and
      `RESEARCH_URL_MAX_REDIRECTS` redirects), so an address that is private, redirects to a
      private one or answers nothing is refused to the person at once, and the run opens
      with the screened text already kept. Only port 443 is fetched, and the connection goes
      to the address that was checked. Default: keep it; the alternative is a worker task.
- [ ] **The topic reaches a model only through the bank's own run (D-98).** This package
      makes no model call: the topic is kept on the bank's request, screened, and never in a
      log, audit, outbox or run row. The runner that works the request (the Agent SDK leg,
      AGT-06) must send it through `apps.shared.ai`, the logged wrapper the bank's switch
      stops; that leg's package owns the proof.
- [ ] **The re-tag is answered by `watch-sweeper`, and its batch is filed through
      `requests.file_retag`.** No runner files a batch yet: the mock runner in E2E files
      none, so the console's re-tag form shows the request working and never a batch there.
      AGT-S7 proves the batch at the integration level. `RESEARCH_REQUESTS_PER_MONTH` is 30.
- [ ] **A run stopped from outside reads as `failed`**, on a research request and in "What
      bleqq watches" (whose read broke on the `interrupted` status two merged packages
      brought together; fixed here).
- [ ] **Who decides a re-tag batch an agent files.** Built: a second person holding
      `proposals.review`, with a passkey, and never the proposer. An agent reviewer is
      refused (409 `person_review_required`) and no API key reaches the route. Default if you
      say nothing: it stays person-only.
- [ ] **A large batch is slow to approve.** Each approved row re-indexes its obligation in the
      same transaction, about 25 ms a row, so approving a full batch of 100 takes a couple of
      seconds, over the 250 ms budget (a logged warning, not an error). Default if you say
      nothing: it stays in one transaction, as PRO-02 asks; a background job is the change if
      it is felt.

## c11-e2e-console: the console's agent journeys (2026-09-25, AGT-03, AGT-04, PRO-04, ADM-02)

Nothing waits for these; each has the default the build took.

- [ ] **The E2E stack reads its own copy of the agent definitions.** A version is published
      only from a folder the build ships, and `backend/agents/` ships no watch-sweeper
      folder the E2E seed has not already published, so AGT-S4's journey had nothing to
      publish. `start-backend.sh` now copies `backend/agents/` to a scratch directory, adds
      fixture folders v3 to v5 (v1's definition under the new number), and releases v1 in
      the copy (`status: active`) so a bank's agents page lists bleqq's watch (AGT-S13). The
      server reads the copy through `AGENT_DEFINITIONS_DIR`, which settings honour only
      under `E2E_MODE` (refused when deployed). Default: keep it. Say if you would rather
      ship a real sweeper v2 folder and release the sweeper in `backend/agents/` itself.
- [ ] **Four journeys send requests the screen never offers.** AGT-S4, AGT-S13, PRO-S8
      and ADM-S4 prove the server's own 403 or 409 with a direct request that reuses the
      bearer the web app itself sent (the access token lives only in the app's memory);
      nothing is minted, stored or set on the browser. Default: keep it, as the way a
      journey proves a refusal the UI already prevents.
## acc-scoped-reads: what a bank's own agent reads in the library, answered by default (2026-09-25, ACC-02, ACC-04, ACC-07)

- [ ] Default taken: only an agent access credential is narrowed. A bank's own API key bound
      to no entry (the integration keys of ID-10) reads the library, the overlay and the
      bank's own private records as it did before. Say if those keys should be confined too.
- [ ] Default taken: the bank's own tags on an obligation travel with the register overlay:
      an agent reads them only while tenant reach is on for the bank and the entry, and
      never on an obligation under a standard, like the overlay itself.
- [ ] Default taken: a personal access token that names no entry is confined to the bank's
      footprint and shared records, and never reads the overlay (reach needs an entry).
- [ ] Default taken: `GET /obligations/{obligationId}` reads a stable key in the id's place,
      so the MCP server's `get_obligation` needs no path of its own; a slug that is not a
      UUID now answers 404 rather than 422.
## acc-what-applies: what applies and what a narrowed entry could not see, answered by default (2026-09-25, ACC-06, ACC-07)

- [ ] Default taken: every answer to an agent access credential, errors included, states its
      scope in the `Agent-Access-Scope` header (entry, departments, products, as of);
      `what-applies` carries it in its body too. Say if the other agent reads should carry it in
      their bodies as well.
- [ ] Default taken: a description touches a term outside an entry's scope when every word of
      one of the term's labels is in it, or when the term's usage note shares
      `AGENT_ACCESS_NOTE_MATCH_WORDS` (2) words with it. A word match, not pg_trgm, so it is
      deterministic and works with AI off. A false "ask compliance" is the safe failure.
- [ ] Default taken: what-applies answers a credential without `tenant:read`, or with reach off,
      with the library list alone (`registerRead` says why) rather than a 403, so the list an
      agent builds from is never withheld.
- [ ] Default taken: the bank's own private obligations are counted (`ownRecordsLeftOut`) and never
      listed (D-57).

## acc-personal-grants: personal access tokens and the one credential list, answered by default (2026-09-25, ACC-03, ACC-09)

- [ ] Default taken: a member lists and revokes their own tokens (`GET /me/tokens`,
      `DELETE /me/tokens/{id}`) with a session alone, without `tokens.create`, so a person
      who lost the permission can still stop what they minted. Minting keeps
      `tokens.create` and a passkey step-up.
- [ ] Default taken: a scope the member's own permissions do not back is refused at mint
      (`scope_not_held`) rather than minted and refused on first use, and `tenant:read`
      without an entry is refused (`entry_required`) rather than minted to no effect.
      A bank's unbound key keeps its old rule: `tenant:read` is withheld when used.
- [ ] Default taken: any member holding `tokens.create` may name any live agent access
      entry of their bank on their token; the entry only narrows what the token reads, and
      its reach toggle still bounds `tenant:read`. Say if naming an entry should need the
      entry's owning team or `agent_access.manage`.
- [ ] Default taken: the bank-wide list and revoke stay on `/tenant/api-keys` under
      `integrations.manage`, now showing every key and token with its kind and the entry or
      person behind it; revoking needs no step-up, because it only takes power away.

## acc-fe-admin: the Access tab and tenant reach panel, answered by default (2026-09-25, ACC-01, ACC-03, ACC-08)

Nothing waits for these; each has the default the build took.

- [ ] **The key dialog does not print the longest expiry.** `AGENT_ACCESS_KEY_MAX_DAYS` is a
      server setting no route exposes, so the card's "At most 90 days, so 24 Dec 2026 at the
      latest" would mean copying the number into the frontend. Default: the hint says a key
      never lives longer than the platform allows, an empty date takes the longest, and the
      server's `expiry_too_late` renders under the form. Say if `GET /agent-access/{entryId}`
      (or a settings read) should carry the maximum so the dialog can name the date.
- [ ] **Without `security.manage` the Access tab cannot know the organisation's switch.**
      `GET /tenant/reach` needs it, so a member holding `agent_access.manage` alone sees
      "Whether our own agents may read our register decisions is set under Security" and no
      "Reads our register" or "Library only" pill, rather than a guess. Every seeded admin
      holds both. Say if the entry should carry the effective reach itself.
## d89-scope-items-logic: scope items on the regulatory scope request (2026-09-25, OWN-01, FP-02, D-91)

- [ ] Default taken: a scope item's key is derived from its name when it is asked for and is
      never reused, so asking again after a decline gives `…_2`. The screens show the name;
      the key is what the outbox event and the research carry. Say if a person should type
      the key instead.
- [ ] Default taken: `FOOTPRINT_CHANGE_MAX_TERMS` is 50 per list (terms added, terms removed,
      items added, items removed) and the decision note is capped at 2000 characters (H24).
      Say if either should be different.
- [ ] Default taken: `research` reads `waiting_for_agent` for every item in scope until the
      bank's own agent's research (d89-agent-research) reports how it stands; removing an item
      stops nothing that agent already filed, which stays in the bank's own queue.

## acc-mcp-tools: how the MCP server's tools call the API (2026-09-25, ACC-05, ACC-08, ACC-09)
Built on these defaults; each stays yours to overrule.
- [ ] **A tool is its REST route, run as a request of its own.** `tools/call` builds the
      request to the route behind the tool with the caller's own credential and lets Django
      route it, so the authentication class, the agent access fence, the scope gate, the
      logic and the pagination are the route's, and the structured content is its body.
      The one thing not repeated is the rate: a tool call is one request of the
      credential's `AGENT_ACCESS_RATE_PER_MINUTE`, not two. Default: so.
- [ ] **A tool the list did not offer still reaches its route.** A credential calling a tool
      its scopes do not reach gets the route's own refusal (`permission_denied`,
      `tenant_reach_off`) as a tool error, rather than the protocol's "unknown tool", so the
      answer is the one the REST API gives. Only a name the server has no tool for is -32602.
- [ ] **An earlier revision gets a list inside an object.** Revision 2025-11-25 takes only an
      object as structured content, so `list_upcoming_changes` answers `{"items": [...]}`
      there; revision 2026-07-28 gets the route's array as it is.
- [ ] **The access log names the tool.** A tool call's row carries the tool's name
      (`get_obligation`, not `mcpMessage`) with the route's status, filters and record
      count; `tools/list` and the handshake stay logged as `mcpMessage`.
## acc-fe-personal-grants: the tokens screen and the credential list, answered by default (2026-09-27, ACC-03, ACC-08)

- [ ] Default taken: "Read as an agent" on the token form appears only to a member holding
      `agent_access.manage`, because `GET /agent-access` is read under that permission. A
      member without it mints tokens that name no entry, so `tenant:read` (which needs an
      entry) is disabled on the form with that reason. Say if every holder of `tokens.create` should pick an
      entry; that needs a narrow read of the bank's live entries (id and name) for them.
- [ ] Default taken: My access tokens is in every member's account menu, not only for holders
      of `tokens.create`, because a token held stays listed and revocable after the permission
      goes, and the design card gives the page no denied state.
- [ ] Default taken: the expiry hint names no day count. The maximum is the server setting
      `PERSONAL_TOKEN_MAX_DAYS`, which no route exposes; a date beyond it renders the server's
      `expiry_too_late` in place. Say if the screen should state the number.

## r2-j8-isolation: what J-8 proves by URL, answered by default (2026-09-27, TEN-S7, NFR-01)

Nothing waits for these; each has the default the build took.

- [ ] **Revoking another bank's key asks for the passkey before it says "not found".**
      `POST /agent-access/{entryId}/keys/{keyId}/revoke` checks the caller's fresh step-up
      before it looks the key up, so tenant B without a fresh passkey gets 403
      `step_up_required` for tenant A's key, the same answer it gets for any id at all; with
      one it gets 404. Nothing of A's leaks either way. Default: the gate order stays, and the
      journey steps up for real before it asks. Say if a record lookup should come first.
- [ ] **A security policy and a bank's agent settings have no address of their own.** Both
      are per bank, read as "ours", so no URL can name tenant A's. Default: J-8 proves B's
      security page shows B's own limits, never A's seeded 45 minutes, and that A's agent
      answers 404 to B's settings change (`PATCH /agents/{id}`) and pause.
## d89-private-records: the bank's own queue, answered by default (2026-09-27, INV-07, OWN-03, OWN-04, D-115)

Built on these defaults; each stays yours to overrule.

- [ ] **The queue lists what waits, and nothing decided.** `GET /private-proposals` answers
      the bank's open proposals, oldest first. Default: a decided proposal leaves the list
      (its audit rows keep the decision). Say if the bank wants a decided tab as the
      console has.
- [ ] **A bank's own obligation sits under a bank's own instrument.** A private obligation
      naming a shared instrument, or a shared one naming the bank's own, is refused (422).
      Default: so, so that nothing of one zone ever hangs under the other. The alternative
      is a bank's own duty under a shared law, which ADR 0059 does not ask for.
- [ ] **A version of a bank's own obligation is not proposed in R2.** Its later wording
      waits for a scenario that needs it; today a version is always of a shared record.
- [ ] **Support sessions read the shared library only.** Platform support under a grant
      never sees the bank's own records: lists leave them out and their addresses are 404,
      as for another bank (OWN-04).

## d89-agent-research: the bank's own agent researches an approved scope item (2026-09-27, OWN-02, AGT-04, AGT-05, D-98)

Defaults taken; nothing waits on them.

- [ ] **An item that cannot be researched when it is approved waits.** With no
      `scope-researcher` of the bank's own switched on and unpaused, the bank's AI off, or its
      cap reached, the approval opens nothing and one `scope_item.research_waiting` audit row
      names why; the item reads "waiting for your agent". Switching the agent on later does
      not open research on items already in scope. Default: keep it; the follow-up is a
      "research now" action on a waiting item, or opening waiting items when the agent is
      switched on.
- [ ] **A duplicate is refused by stable key as well as by official reference**, each against
      the bank's own records only (409 `already_in_our_library`). Another bank's record, and
      the shared library's, are no duplicate of the bank's own.
- [ ] **A duty is filed under an instrument the library already holds.** A new obligation
      names an existing instrument, so a duty of an instrument the same run proposes cannot be
      filed until that instrument is approved; the creation check this package reuses decides
      which instruments a bank's own duty may name. AGT-S16's two obligations sit under a
      shared instrument.
- [ ] **What reaches the model is ADR 0061's three fields, each cut to
      `SCOPE_RESEARCH_TEXT_MAX_CHARS` (2000).** The item's description never does. The runner
      leg that calls the model (AGT-06's Agent SDK runner) reads them from
      `scope_research.run_input` and sends them only through `apps/shared/ai.py`.
## security-review-c8: two questions from the chunk 8 security review (2026-09-27)

The review is `docs/reviews/CHUNK8_REVIEW.md`. Its medium findings are fixed; these two are
policy, each built on a default you may overrule.

- [ ] **A Statement of Applicability unit's title in the audit trail (HARDENING H52).** A unit's
      reference and title are in the bank's own words and are written into the before and
      after values of its audit rows, as a name. R2_CROSS_CUTTING (m) keeps a person's typed
      text out of audit values and names no exception for a title. Default if you say nothing:
      the next package in `apps/register` keeps the reference and names the title as edited,
      as `updateGap` does for its typed fields. The alternative is to accept a record's own
      name in its audit values, as org units, products and gaps' `subject_title` already are.
- [ ] **Link rows deleted when a link ends (HARDENING H64).** `team_member`,
      `licence_service_term` and `tenant_product_term` rows are deleted when a membership or a
      link ends, each with its before and after in the audit row. Section 5 says nothing is
      overwritten; R2_CROSS_CUTTING (l) lists actions, internal links and units as never
      deleted and does not list these. Default: link rows may go, the audit keeps them.

## security-review-c9: the chunk 9 security review (2026-09-27, CAS-05, CAS-06, NFR-01)

- [ ] **The c9-signoff question above is answered by its option (a).** The review rated
      "evidence can leave a case while it waits for sign-off" medium and fixed it without
      touching the state machine's guards: attaching or removing evidence while the case is
      in `signoff` answers 409 `evidence_locked`, as the actions answer `actions_locked`,
      and a removal locks the case first so it queues behind a sign-off request. The screen
      already showed evidence read-only in that state. Say if you want (b), the
      `clean_evidence` guard on `signoff → closed`, as well.
- [ ] **Must the approver also differ from the case's owner?** Four eyes today compares the
      approver with the person who asked for sign-off (AC-CAS1's words). An owner holding
      `cases.signoff` can approve their own work when a colleague presses Request sign-off.
      Default taken: no change, logged as H69. Say yes and the owner joins the guard and
      the CHECK.

## security-review-c10: two questions from the chunk 10 review (2026-09-27, COL-02, D-54)

The review is `docs/reviews/CHUNK10_REVIEW.md`. Both medium findings are fixed; nothing waits on you.

- [ ] **D-54's mail-host guard ships in R3, after chunk 10 starts mailing every member.**
      A deployed environment boots with whatever `MAIL_SMTP_HOST` it is given; the reviewed
      list D-54 asks for is `c14-eu-data-location`'s (R3). Reminders, escalations and the
      weekly digest (R2) carry names, addresses and record titles. Default: unchanged, the
      guard stays in c14 and the relay is chosen by hand until then (HARDENING H78). The
      alternative is to bring the mail-host half of c14 into R2.
- [ ] **A bank's own record title in a mail.** `collab/mail.py` allows a bank's own record
      title in a mail (CHUNK10_TASKS finding 4), and the digest mails an internal item's
      typed name; reminders and escalations deliberately use the change's library title
      instead of an action's typed one. Default: as built, a bank's own record title may
      leave by mail to that bank's own members. The alternative is library titles only,
      with an internal item named by its kind.


## security-review-c11: chunk 11's security review (2026-09-27, AGT-03 to AGT-06, PRO-04, ID-08)

The review is `docs/reviews/CHUNK11_REVIEW.md`. One high and nine medium findings are fixed
in the package; nothing waits on you for them. Defaults taken:

- [ ] **The runner leg must apply runner events before a real runner is switched on (H80).**
      Nothing polls a runner today, so a real run would never report its cost and the cap
      would hold only at open. No environment you deploy can run an agent yet (both runners
      are refused at boot), so this is recorded, not fixed here. Default: lifting ADR 0047's
      refusal waits on H80.
- [ ] **The idle limit has a floor of 15 minutes (`SESSION_IDLE_MINUTES_MIN`).** The web app
      refreshes a session only when its 10-minute access token runs out, so a shorter idle
      limit signed working people out. A bank asking for less gets a 422; a stored lower
      value reads as 15. Say if you want the floor elsewhere (it must exceed
      `ACCESS_TOKEN_TTL_MINUTES`).
- [ ] **The person who asked for a re-tag cannot approve its batch.** A second editor
      decides it, as for any proposal. Enforced in the logic; the database backstop is H93.
- [ ] **Should raising the agents' monthly cap need a passkey step-up (H83)?** It needs
      `agents.manage` only; the AI switch needs a step-up. Default: unchanged until you say.
- [ ] **May a bank add a draft agent definition (H85)?** `tenant-source-watch` v1 is a draft,
      and every bank agent runs on it. Default: unchanged, since the E2E journeys add it.

## security-review-c11-access-d89: the review of agent access and the bank's own records (2026-09-27, ACC-01 to ACC-09, INV-07, OWN-01 to OWN-04)

Nothing waits for these; each has the default the review took. The review is
`docs/reviews/CHUNK11_ACCESS_OWN_REVIEW.md`.

- [ ] **A bank's own records share one key space with the shared library.** A stable key is
      unique across both zones, so a key a bank's own agent filed (and the bank approved) cannot
      later be used by the shared record for the same regulation. The approval now answers 409
      `duplicate_key` rather than 500, and names no owner. Default: keys stay one space. The
      alternative is a namespace for a bank's own keys (for example a prefix the shared grammar
      refuses), set by the server when the bank's own proposal is filed (HARDENING H103).
- [ ] **A bank's own agent reads the bank's layer only with `tenant:read`.** The overlay and the
      bank's tags in the inventory, and the bank's own lists under `/vocab`, now need the
      register's scope as well as tenant reach on for the bank and the entry, as the register
      itself does. Say if a library-only credential should see them once reach is on.
- [ ] **A bank's own agent does not read the source registry.** `GET /sources` and
      `/sources/coverage` answer an agent access credential 403 `permission_denied`; the
      platform's own agents keep them. Say if a bank's agent should read the registry.
- [ ] **J-8 reaches for tenant A's own seeded agent.** J-8 and the chunk 11 seed both made
      tenant A's source watch agent, so the merged seed let whichever ran first decide whether
      it was on. J-8 now seeds no agent of its own and reaches for the chunk 11 seed's
      (r2-gallery-coldstart-demo's resolution, kept at integration).

## r2-perf: the R2 performance pass, defaults taken (2026-09-27, NFR-02, HOM-03, HOM-05, REG-02)

Every R2 operation is measured and recorded (`backend/perf/routes.py`, `baseline.json`); these
are the places it found over budget that a small change could not fix. Nothing waits on you
unless you want one of them changed.

- [ ] **The roadmap has no end without `to`.** `GET /roadmap` answers everything ahead in one
      page. On a slot of 3,000 obligations and 415 register entries it answered 711 items in
      about 640 ms against 250 (HARDENING H108). Default taken: unchanged, because leaving `to`
      out is documented as "everything ahead". Say if it should be paginated (CLAUDE.md
      section 6 asks for it) or take a default end date as a setting, such as eighteen months.
- [ ] **Just-in-time compilation is off on every connection** (D-116): search at scale
      went from 5.9 s to 0.37 s. The app sends `-c jit=off` when it connects. If Railway's
      database is ever reached through a pooler that refuses startup options, run
      `ALTER ROLE cw_app SET jit = off` once instead. Default: the connection option.
- [ ] **A committed paste of 100 units runs over 250 ms** (about 420 ms median, 480 ms p95), and
      100 applicability answers in one call sit at the edge (about 245 ms p95), because each
      line writes its audit and outbox pair, twice for a pasted unit, as the invariant asks
      (HARDENING H109). Default: kept, as a person does it rarely and the answer is still
      under a second. The fix, if you want it, is one savepoint and batched inserts inside
      `record()`'s mechanics.

## d89-controls: a control of the bank's own obligation (2026-09-27, OWN-05, REG-05, D-99)

Built on these defaults; nothing waits on them.

- [ ] **A control names an obligation the bank already holds.** The agent files a control
      against one of the bank's own obligations in force, by its stable key; a control of an
      obligation still waiting in the queue is refused (422 `unknown_key`) and the agent files
      it on a later run. Default: so, because a link needs the register entry of a record
      that exists. The alternative is a control that rides on its obligation's proposal.
- [ ] **One control may serve several duties.** Approving a control whose name the bank
      already holds as a live control links that item rather than making a second one; a
      retired one of the same name is refused until it is restored.
- [ ] **What a control holds.** A name and an optional reference, the fields REG-05's internal
      item has that a public source can give; owner, team, review dates and the bank's own
      links stay the bank's to set on the item afterwards.

## d89-e2e-journey: J-12 and the bank's own records on screen (2026-09-27, OWN-01 to OWN-04, J-12)

Defaults taken; nothing waits on them.

- [ ] **The journeys play the mock runner's report with a management command.** The mock
      runner files nothing and nothing polls a run for findings yet (the Agent SDK runner leg,
      AGT-06, is a later package). So J-12 and PRO-S15 call `manage.py e2e_scope_findings`
      (E2E only, refused deployed, like `seed_e2e`): it builds findings from the run's own
      input (`scope_research.run_input`) and files them through
      `runner_events.apply_finding`, the door a real runner's findings will use. Default:
      keep it until the runner leg lands, then the journeys wait for the runner instead.
- [ ] **A duty is filed only once the bank holds its instrument.** d89-agent-research files a
      bank's own duty under an instrument that exists, and d89-private-records puts a bank's
      own duty only under a bank's own instrument, so J-12 approves the instrument first and
      the duties arrive after it. Say if an agent should file a whole instrument with its
      duties in one go (a batch of the bank's own, a proposals change).
- [ ] **Tenant A's seeded agents are two.** The seed switches tenant A's `scope-researcher`
      on (manual cadence, never due) beside its source checker, so the research panel on
      Agents now asks which agent; AGT-S7's helper picks the source checker by name.
- [ ] **The scope screen still reads "Waiting for your agent" while research runs.** The
      item's `research` state is computed as waiting until more states are built
      (d89-scope-items-logic's default); the journey waits on the run, not on the screen.

## r2-int-w567: My work stays out of the public demo, answered by default (2026-09-27, HOM-05)

- [ ] **Should the public demo show My work?** Waves 5 to 7 add My work (`/work`) to the
      navigation. Its answers come from `GET /me/work` and `GET /me/comments`, and the demo's
      recordings guard (`frontend/src/features/demo/demo.test.ts`) refuses any recorded
      answer under `/me/`, the rule that keeps a person's sessions, keys and settings out of
      the public page. Default taken (7d42d375): the guard stands and the demo walk leaves My work out,
      as it does administration and the account screens, so a visitor who opens it in the
      demo reads the demo's "not recorded" message. If you want it in the demo, the change
      is to name `/me/work` and `/me/comments` as allowed in that guard and drop the
      exclusion in `frontend/tests/e2e/demo.journey.spec.ts`.

## r2f-site-trust: SEB's web filter blocks www.bleqq.com as Suspicious (2026-09-28)

The code half is built: unknown addresses answer 404, `robots.txt` opens the public page and a
sitemap lists it, `/.well-known/security.txt` exists, and every page sends HSTS, nosniff,
Referrer-Policy and Permissions-Policy. The rest is DNS, Cloudflare and the filter vendors, in
this order; `docs/runbooks/DNS_DOMAINS.md` ("Site trust") has what was found and why.

- [ ] **www.** Cloudflare, Rules › Create rule › Redirect Rule: request URL `https://www.bleqq.com/*`
      to `https://bleqq.com/${1}`, 301, query string preserved (or attach `www.bleqq.com` to the
      frontend service in Railway; the redirect is better, one host per page). Today www answers
      Railway's fallback 404 JSON.
- [ ] **Always Use HTTPS** on in Cloudflare (SSL/TLS › Edge Certificates).
- [ ] **SPF**: `v=spf1 include:secureserver.net include:spf.brevo.com -all` on `bleqq.com`.
- [ ] **DKIM**: add Brevo's DKIM record(s) for `bleqq.com`, exactly as Brevo shows them, DNS only.
- [ ] **DMARC**: once the reports are clean, `_dmarc` to
      `v=DMARC1; p=quarantine; rua=mailto:rua@dmarc.brevo.com`.
- [ ] **The security mailbox.** The repo documented no security contact, so `security.txt` names
      `mailto:security@bleqq.com` (default taken). Create that mailbox or alias, or tell an agent
      the address to use. Renew the file's `Expires` (2027-09-27) each year; the public journey
      fails once it has passed.
- [ ] **HSTS subdomains.** The header is `max-age=31536000` only. When every `bleqq.com`
      subdomain is known to serve HTTPS, say so and an agent adds `includeSubDomains` (and
      `preload`, if you want the preload list; it is slow to undo).
- [ ] **Who runs the site.** The public page names no company, organisation number or postal
      address, and a reviewer at a filter vendor or a bank looks for them. Give the legal name,
      organisation number and address you want shown, and an agent adds them to the footer in
      en and sv. Also check `NEXT_PUBLIC_SUPPORT_CONTACT` is set on the production web service,
      or the page's Request access has no address.
- [ ] **The filters, after the steps above are live and this package is deployed.** Ask SEB IT to
      recategorise or allow `bleqq.com`. Submit `bleqq.com` as Business / Software (Financial
      Services where offered) to: Zscaler `https://sitereview.zscaler.com/`, Palo Alto Networks
      `https://urlfiltering.paloaltonetworks.com/`, Broadcom (Symantec)
      `https://sitereview.bluecoat.com/`, Cisco Talos
      `https://talosintelligence.com/reputation_center/web_categorization`, Fortinet
      `https://www.fortiguard.com/webfilter`, Forcepoint `https://support.forcepoint.com/s/site-lookup`
      (checked 2026-09-28, `Verification_Log.md`).
- [x] **Broadcom (Symantec) rated the app host Suspicious; it answers Finance since 2026-11-11,
      11:00 UTC.** The owner's request for `http://app.bleqq.com/` came back the same day: the
      automated system "has left this URL categorized as: Finance". Still open: confirm from
      SEB's network once the proxies hold the new category (Broadcom: usually within a few
      hours), and look `https://app.bleqq.com/sign-in` up in Site Review; submit it too if it
      still reads Suspicious. What was found before, for the record: Its Site Review answered
      "Suspicious" for `https://app.bleqq.com/sign-in`, "rated by our WebPulse system": the host
      is not in Broadcom's database, so it was scored in real time on reputation. Seen from
      outside the same day, the site's own steps are live (www redirects to the apex, the hosts
      are split, the headers, `security.txt` and the 404 are served), so the filter step above
      waits on nothing. A review takes one URL and a subdomain can be rated apart from its
      domain, so submit three: `https://bleqq.com/`, `https://app.bleqq.com/sign-in` and
      `https://api.bleqq.com/` (the app calls it on every page load; with it blocked a person
      sees "Loading your session…" and then "Try again"). At `https://sitereview.symantec.com/`
      look the URL up, press Other under the result, suggest Business/Economy, and say in the
      comment what the service is, that access is by invitation and that `bleqq.com` is the
      public page. Broadcom gives 24 to 48 hours for an accepted change. SEB IT allowing
      `*.bleqq.com` (`r2f-host-split`, step 7) does not wait for it.
- [x] **Two Cloudflare switches that change the sign-in page (2026-11-11; both off, checked from
      outside at 07:44 UTC the same day).** Broadcom's rater
      votes on what a page loads, and names "obfuscated scripts" on a new, low-traffic site as a
      reason for a higher risk level. Cloudflare adds two scripts to our pages that the repo does
      not contain. (1) **Email Address Obfuscation**, on by default: on sign-in and enrolment it
      rewrites the privacy and security addresses to `/cdn-cgi/l/email-protection#…` and adds
      `email-decode.min.js`. Turn it off: Security › Settings › Email Address Obfuscation › Off.
      (2) **Web Analytics**, automatic setup: every page, the signed-in screens included, loads
      `static.cloudflareinsights.com/beacon.min.js` and posts to `/cdn-cgi/rum`. That is
      third-party analytics inside the application, which a bank's vendor review will ask about.
      Turn it off: Web Analytics › Manage site › Disable. Then ask an agent to check from outside
      that both scripts are gone.
- [ ] **The app host's front door is now the public page for a visitor (2026-11-11).** From
      SEB's network `bleqq.com` opened and `app.bleqq.com` was denied, on the same addresses and
      the same service, so the difference was what each host answers. `https://app.bleqq.com/`
      now answers a browser without a session with the public page, rendered on the server; a
      signed-in browser gets the app, told apart by a marker cookie that holds no secret
      (`cw_signed_in`). Defaults taken: the same page as on `bleqq.com`, which stays its
      canonical address; a marker of one day; sign-in and every other app address unchanged. It
      is not proven to change Broadcom's rating, so the review request above and SEB's allowlist
      are still needed. `docs/runbooks/DNS_DOMAINS.md` ("The app host's front door") has the rule.
- [x] **The API under the app host: `API_INTERNAL_URL` on `grc-front` (set by you, 2026-11-12).**
      On 2026-11-11 SEB's filter let `app.bleqq.com` through, the sign-in page loaded, and the
      passkey button answered "The server could not be reached": the page's call to the second
      host, `api.bleqq.com`, gets no answer on the bank's network (your Network tab: `options`,
      no status, 0 bytes). ESC-App and the older bleqq make no such call, because their web
      server passes `/api` on to the backend. The first attempt here sent that call to the
      API's address behind Cloudflare and Cloudflare refused it (error 1000); nobody could sign
      in from 01:16 to about 02:05 UTC on 2026-11-12, and it was taken back. ADR 0068 has the
      cause. The second attempt went in two steps: the route first, switched off until you set
      `API_INTERNAL_URL=https://grc-backend-staging.up.railway.app`, which you did; at 04:12
      UTC the route answered on the live site with the API's own answers; then the browser was
      switched to it. Everyone signs in once more. To undo all of it, a revert of the switch is
      needed first: deleting the variable alone would now stop the web service's next build.
- [ ] **Test sign-in from the bank's network.** "Sign in with a passkey" on `app.bleqq.com`
      from an SEB device. The browser now calls no second host. If it still fails, send the
      Network tab with the **All** filter on.
- [ ] **`NEXT_PUBLIC_API_URL` on `grc-front` can be deleted.** Nothing reads it any more.
- [ ] **Move the route to the private network, in a calm hour.** Today the web server reaches
      the API on its Railway address, over Railway's public edge. The private address is
      shorter, would give the API the caller's own address again for certain, and would let
      the Railway address, a door to the API that Cloudflare does not guard, be deleted. It
      needs a fixed port, and Railway picks the API's port itself: (1) read the port the API
      listens on in `grc-backend`'s deploy log ("Listening at"); (2) add `PORT` with that same
      number to `grc-backend`, so nothing changes for `api.bleqq.com`; (3) add
      `,grc-backend.railway.internal` to its `ALLOWED_HOSTS`; (4) set `API_INTERNAL_URL` on
      `grc-front` to `http://grc-backend.railway.internal:<that port>`; (5) tell me, and I call
      the route from outside as on 2026-11-12.
- [x] **The cache was far from the API: every sign-in call waited 430 ms for it (2026-11-12; you
      moved Redis to the API's region the same day).** Measured on the live API from outside, by
      the time the API reports for itself (`Server-Timing`). Before: a call that touches neither
      the database nor the cache took 0.4 ms, while refresh, sign-out and the passkey options
      took 431 to 451 ms every time. Each asks the cache three times for the per-address limit,
      so one question to the cache cost about 144 ms; the database was close. After your region
      change, at 09:41 UTC: refresh 2.4 to 2.8 ms, sign-out 3 to 5 ms, the passkey options 9 ms,
      `/health/` 89 to 141 ms where it was 1295 ms. Nothing changed in the code.
- [ ] **Which address the API now sees for a caller.** Over the Railway address a call passes
      Railway's edge twice, and its handling of `X-Forwarded-For` is not documented, so the
      per-address sign-in limit (30 calls a minute) and the security log may read the web
      service's address for everyone. Open your own row in the security log after signing in
      and tell me which address it shows; that also settles the older `TRUSTED_PROXY_HOPS`
      item above.

Defaults taken: the sitemap lists `/welcome` only, since `/` is the signed-in home that sends a
visitor on to `/welcome`; robots.txt allows `/` so a crawler that starts there follows on, and `/`
keeps `noindex` like every app page. The canonical host in robots.txt, the sitemap and
security.txt is `https://bleqq.com`, the host that serves the public page today; a test
deployment serves the same files.

## r2f-host-split: the public page on bleqq.com, the app on app.bleqq.com (2026-09-28)

Built and off until you set two variables: on `bleqq.com` the front door becomes the public
page itself, rendered on the server, and sign-in and the app move to `app.bleqq.com`,
where every page says noindex. The sign-in and enrolment pages now carry, in their first byte,
what the service is, the company name linking to the public page, and the privacy and security
contacts. `docs/runbooks/DNS_DOMAINS.md` ("The public site and the app on their own hosts") has
the rules and why. Do the steps in this order; each check tells you the step worked.

- [ ] **1. The domain on Railway.** Web service › Settings › Public Networking › `+ Custom Domain`
      › `app.bleqq.com`. Railway shows a `CNAME` target and a `TXT` record.
- [ ] **2. DNS in Cloudflare.** Add the `CNAME` `app` → the target Railway showed,
      and the `TXT` exactly as shown (both are required; without the TXT Railway answers 404).
      If you leave the CNAME proxied (orange cloud), SSL/TLS must be **Full**, not Full (Strict).
      Wait until Railway shows the domain as ready (certificate usually within an hour).
      *Check:* `https://app.bleqq.com/sign-in` shows the sign-in page. Nothing has
      changed on `bleqq.com` yet.
- [ ] **3. The api service's variables**, then redeploy api:
      `CORS_ALLOWED_ORIGINS=https://app.bleqq.com`,
      `WEBAUTHN_ORIGINS=https://app.bleqq.com`,
      `WEBAUTHN_RP_ID=app.bleqq.com`,
      `APP_BASE_URL=https://app.bleqq.com` (or delete it: it then follows the first
      CORS origin). `ALLOWED_HOSTS` and the api host stay as they are; the api host must stay
      under `bleqq.com`. **From this moment every existing passkey stops working** (step 5).
- [ ] **4. The web service's variables**, then redeploy web (no rebuild is needed; both are read
      at run time): `PUBLIC_SITE_HOST=bleqq.com,www.bleqq.com`,
      `APP_HOST=app.bleqq.com`. `NEXT_PUBLIC_API_URL` stays as it is.
- [ ] **5. Re-enrol.** The RP ID changed, so everyone re-enrols (default taken: the runbook's
      rule, the exact app host; keeping `bleqq.com` as the RP ID would spare the re-enrolment but
      let every bleqq.com site ask for the passkeys, and production moves host anyway). Yourself:
      `python manage.py bootstrap_platform --admin-email <a new address of yours> --role platform_admin` on the api
      shell (it refuses your old address, which still holds its dead passkey), then enrol from
      the email. A test bank's first admin: the platform re-issues it with
      `POST /api/v1/console/tenants/{tenantId}/members/{userId}/reissue-enrolment`, for which the
      console has no screen yet, or create the test bank again; everyone else is re-issued by
      their admin from Admin › Members. Say if you want the console screen or a shell
      re-enrolment for platform staff, and an agent builds it.
- [ ] **6. Check from outside** (or ask an agent to):
      `curl -sI https://bleqq.com/` → 200 and no `x-robots-tag`;
      `curl -s https://bleqq.com/ | grep -c "Access is by invitation"` → at least 1 (the whole page
      without JavaScript); `curl -sI https://bleqq.com/sign-in` → 301 to
      `https://app.bleqq.com/sign-in`; `curl -sI https://bleqq.com/welcome` → 301 to
      `https://bleqq.com/`; `curl -sI https://app.bleqq.com/sign-in` → 200 with
      `x-robots-tag: noindex`; `curl -s https://app.bleqq.com/sign-in | grep -c "About this service"`
      → at least 1; then sign in with your new passkey, and press the demo on `bleqq.com`. If
      `bleqq.com/sign-in` answers 200 instead of 301, the host name the web service sees is not
      the one set in step 4: tell an agent.
- [ ] **7. SEB IT.** Ask SEB IT to allowlist `*.bleqq.com` (and `bleqq.com`) in the web filter
      and proxy, for HTTPS, not only `bleqq.com`: the public page, the app and the API are
      separate hosts. `docs/assurance/network-access.md` says what each host serves; send it with
      the request. Then do the filter-vendor step of `r2f-site-trust` above, so the reviewers see
      the split site.
- [ ] **The privacy address.** The sign-in and enrolment pages name `privacy@bleqq.com` (default
      taken; nothing in the repo named one). Create that mailbox or alias, or give an agent the
      address to use (`frontend/src/shared/brand.ts`).
- [ ] **Onboarding a bank.** `FIRST_RUN_SETUP.md` now asks every bank, before its first person
      enrols, to allow `*.bleqq.com` in its filter and proxy. Nothing to do now; it is there for
      the first bank.

Defaults taken: only a page load moves on the public host (`Sec-Fetch-Dest` is `document`, or
absent as from a crawler), so the demo frame and the app inside it still load there; a browser
that sends no `Sec-Fetch-Dest` at all (Safari before 16.4) sees the public page in the demo frame.
Unknown paths on the public host go to the app host, which answers them 404 as today. Any host
not named in either variable, such as the service's own `*.up.railway.app` address, behaves as
before. `docs/assurance/` held nothing yet, so this package added `network-access.md` there
alone; chunk 14's `README.md` lists it.

## d126-register-codes: licence codes Finansinspektionen defines nowhere public (2026-11-09, D-126)

Every business name and licence line in FI's register is now mapped from FI's own sources,
except 18 bare codes that no FI source found defines: FI's code list stops at 2018. They are
left unmapped rather than guessed, so they add nothing to any bank's scope suggestion.

- [ ] **Ask FI** (finansinspektionen@fi.se, subject "Sökning företagsregistret") for the
      meaning of: IM_MR_SA, IM_MR_VARSVAR, SAKRVP, HDP, LDP (SEB carries these five), SWPR,
      12:6, KL2, KL3, KL4U, VPOMA, sNSFR, OASA, FAIF, EU17, LMT1, LMT4, IM_SRW. Send the answer
      on and they go into `backend/apps/tenants/register_terms.json`.
- [ ] **Decide the IPS licence** ("Tillstånd att bedriva pensionssparrörelse (IPS)"). It fits
      `account_type:pension`, but mapping it lets the group-scope rule propose taking pension
      out of a group company that offers pension through insurance without an IPS licence.
      Left unmapped until you say which way.

