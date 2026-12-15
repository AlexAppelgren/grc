using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Organisation;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ComplianceWatch.Tests;

/// <summary>
/// TEN-S2, TEN-S10, TEN-S13, TEN-S14 and TEN-S15 (backend/apps/tenants/app.md): the organisation's
/// units, licences and products, and the legal entities filled in from the public registers on
/// the mock registers. The register tests share the mock's Example Group, so they sit in this
/// one class, whose tests run one at a time, and each first retires the units an earlier one left.
/// </summary>
public sealed class OrgUnitsTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string BankNumber = "556000-0001";
    private static readonly string FondLei = MockRegisters.Companies[1].Lei;
    private static readonly string LivLei = MockRegisters.Companies[2].Lei;

    private static async Task<string?> Code(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();

    private static async Task<JsonElement> Json(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static Task<HttpResponseMessage> Patch(Person person, string url, object body, int? version = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, url) { Content = JsonContent.Create(body) };
        if (version is { } v) request.WithIfMatch(v);
        return person.Client.SendAsync(request, Ct);
    }

    private static string Unique(string name) => $"{name} {Guid.NewGuid().ToString()[..8]}";

    [Fact]
    public void A_register_page_reads_as_its_lines_and_a_page_of_unclosed_comments_is_unavailable_in_bounded_time()
    {
        var lines = LiveRegisters.Page("<h1>Example Bank</h1><!-- note --><dl><dt>Branches</dt><dd>Oslo</dd></dl><script>var x = '<b>';</script>"u8.ToArray());
        Assert.Equal(["Example Bank", "Branches", "Oslo"], lines.Select(l => l.Text));
        Assert.True(lines[0].Heading && lines[1].Label && !lines[2].Label);

        // Each unclosed comment makes the tag pattern scan to the end of the page: quadratic, so one match is bounded.
        var hostile = System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("<!--", 500_000)));
        var started = System.Diagnostics.Stopwatch.StartNew();
        Assert.Throws<RegisterUnavailable>(() => LiveRegisters.Page(hostile));
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(30), $"the page held the reader for {started.Elapsed}");
    }

    [Fact]
    public async Task TEN_S2_legal_entities_and_products_are_scoped_like_obligations()
    {
        var admin = await app.Person("admin");
        var reader = await app.Person("reader");
        var group = await Json(await admin.Client.PostAsJsonAsync("/api/v1/tenant/org-units", new { kind = "group", name = Unique("Group") }, Ct), HttpStatusCode.Created);
        var entity = await Json(await admin.Client.PostAsJsonAsync("/api/v1/tenant/org-units", new
        {
            kind = "legal_entity", name = Unique("Bank AB"), parentId = group.GetProperty("id").GetGuid(), orgNumber = "556999-0001",
            lei = "549300testbank000001", countryCode = "se", entityTerm = "bank",
        }, Ct), HttpStatusCode.Created);
        var entityId = entity.GetProperty("id").GetGuid();
        Assert.Equal("549300TESTBANK000001", entity.GetProperty("lei").GetString());
        Assert.Equal("SE", entity.GetProperty("countryCode").GetString());
        Assert.Equal("bank", entity.GetProperty("entityTerm").GetProperty("key").GetString());

        var licence = await Json(await admin.Client.PostAsJsonAsync($"/api/v1/tenant/org-units/{entityId}/licences",
            new { licenceType = "banking", reference = "FI 1995", grantedOn = "1995-03-01", serviceTerms = new[] { "custody", "advice" } }, Ct), HttpStatusCode.Created);
        Assert.Equal("banking", licence.GetProperty("licenceType").GetProperty("key").GetString());
        Assert.Equal(["advice", "custody"], licence.GetProperty("serviceTerms").EnumerateArray().Select(t => t.GetProperty("key").GetString()).Order());
        var product = await Json(await admin.Client.PostAsJsonAsync("/api/v1/tenant/products",
            new { name = Unique("Custody"), orgUnitId = entityId, terms = new[] { "custody" }, ownerUserId = admin.Id }, Ct), HttpStatusCode.Created);
        Assert.Equal("custody", Assert.Single(product.GetProperty("terms").EnumerateArray()).GetProperty("key").GetString());
        Assert.Equal("live", product.GetProperty("status").GetString());

        Assert.Equal("unknown_key", await Code(await admin.Client.PostAsJsonAsync($"/api/v1/tenant/org-units/{entityId}/licences", new { licenceType = "time_travel" }, Ct)));
        Assert.Equal("unknown_key", await Code(await admin.Client.PostAsJsonAsync("/api/v1/tenant/products", new { name = Unique("Mirror"), terms = new[] { "se" } }, Ct)));
        Assert.Equal("unknown_member", await Code(await admin.Client.PostAsJsonAsync("/api/v1/tenant/org-units",
            new { kind = "business_area", name = Unique("Retail"), headUserId = Guid.NewGuid() }, Ct)));
        Assert.Equal("validation_error", await Code(await admin.Client.PostAsJsonAsync("/api/v1/tenant/org-units",
            new { kind = "business_area", name = Unique("Retail"), lei = "549300TESTBANK000001" }, Ct)));
        Assert.Equal("validation_error", await Code(await admin.Client.PostAsJsonAsync("/api/v1/tenant/org-units", new { kind = "business_area", name = "Two\nlines" }, Ct)));
        Assert.Equal("validation_error", await Code(await admin.Client.PostAsJsonAsync("/api/v1/tenant/org-units", new { kind = "legal_entity", name = Unique("Bad"), lei = "nope" }, Ct)));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Client.PostAsJsonAsync("/api/v1/tenant/org-units",
            new { kind = "business_area", name = Unique("Lost"), parentId = Guid.NewGuid() }, Ct)).StatusCode);
        Assert.Equal("validation_error", await Code(await admin.Client.PostAsJsonAsync("/api/v1/tenant/products",
            new { name = product.GetProperty("name").GetString() }, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.Client.PostAsJsonAsync("/api/v1/tenant/org-units", new { kind = "group", name = Unique("Mine") }, Ct)).StatusCode);

        // A unit cannot sit under one below it; a stale version is refused; deactivating keeps the row.
        var groupId = group.GetProperty("id").GetGuid();
        Assert.Equal("validation_error", await Code(await Patch(admin, $"/api/v1/tenant/org-units/{groupId}", new { parentId = entityId })));
        var renamed = await Json(await Patch(admin, $"/api/v1/tenant/org-units/{entityId}", new { name = Unique("Bank AB") }, 1), HttpStatusCode.OK);
        Assert.Equal(2, renamed.GetProperty("version").GetInt32());
        Assert.Equal("stale_write", await Code(await Patch(admin, $"/api/v1/tenant/org-units/{entityId}", new { active = false }, 1)));
        var retired = await Json(await Patch(admin, $"/api/v1/tenant/products/{product.GetProperty("id").GetGuid()}",
            new { status = "retired", description = "Safekeeping for funds" }, 1), HttpStatusCode.OK);
        Assert.Equal("retired", retired.GetProperty("status").GetString());

        var page = await reader.Client.GetFromJsonAsync<JsonElement>("/api/v1/tenant/org-units?limit=100", Ct);
        var row = page.GetProperty("items").EnumerateArray().Single(u => u.GetProperty("id").GetGuid() == entityId);
        Assert.Equal("banking", Assert.Single(row.GetProperty("licences").EnumerateArray()).GetProperty("licenceType").GetProperty("key").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("registerEntry").ValueKind);
        var products = await reader.Client.GetFromJsonAsync<JsonElement>("/api/v1/tenant/products?limit=100", Ct);
        Assert.Contains(products.GetProperty("items").EnumerateArray(), p => p.GetProperty("id").GetGuid() == product.GetProperty("id").GetGuid());

        var audit = await app.Db(db => db.AuditEvents.Where(a => a.SubjectId == entityId || a.SubjectId == product.GetProperty("id").GetGuid())
            .OrderBy(a => a.Id).Select(a => new { a.Action, a.Before, a.After }).ToListAsync(Ct));
        Assert.Equal(["org_unit.created", "org_unit.updated", "product.created", "product.updated"], audit.Select(a => a.Action).Order());
        var productUpdate = audit.Single(a => a.Action == "product.updated");
        Assert.Contains("\"rewritten\": [\"description\"]", productUpdate.After);
        Assert.DoesNotContain("Safekeeping", productUpdate.After);
        Assert.Contains("\"status\": \"live\"", productUpdate.Before);
    }

    [Fact]
    public async Task TEN_S10_a_legal_entity_records_a_certificate_it_holds_and_withdrawing_keeps_it()
    {
        var admin = await app.Person("admin");
        var owner = await app.Person("compliance_officer");
        var entity = await Json(await admin.Client.PostAsJsonAsync("/api/v1/tenant/org-units",
            new { kind = "legal_entity", name = Unique("Example Bank AB") }, Ct), HttpStatusCode.Created);
        var entityId = entity.GetProperty("id").GetGuid();
        var department = await Json(await admin.Client.PostAsJsonAsync("/api/v1/tenant/org-units",
            new { kind = "function", name = Unique("Security"), headUserId = owner.Id }, Ct), HttpStatusCode.Created);
        Assert.Equal(owner.Id, department.GetProperty("head").GetProperty("id").GetGuid());
        Assert.Equal("validation_error", await Code(await admin.Client.PostAsJsonAsync(
            $"/api/v1/tenant/org-units/{department.GetProperty("id").GetGuid()}/licences", new { licenceType = "iso_iec_27001" }, Ct)));

        var certificate = await Json(await admin.Client.PostAsJsonAsync($"/api/v1/tenant/org-units/{entityId}/licences", new
        {
            licenceType = "iso_iec_27001", issuer = "Example Certification AB", number = "CERT-42", scopeStatement = "Information security of payments",
            issuedOn = "2025-01-15", validUntil = "2028-01-14", nextAuditOn = "2026-01-15", ownerUserId = owner.Id,
        }, Ct), HttpStatusCode.Created);
        var id = certificate.GetProperty("id").GetGuid();
        Assert.Equal("Example Certification AB", certificate.GetProperty("issuer").GetString());
        Assert.Equal("2028-01-14", certificate.GetProperty("validUntil").GetString());
        Assert.Equal(owner.Id, certificate.GetProperty("owner").GetProperty("id").GetGuid());
        Assert.Equal("validation_error", await Code(await Patch(admin, $"/api/v1/tenant/licences/{id}", new { validUntil = "2020-01-01" })));
        Assert.Equal("unknown_member", await Code(await Patch(admin, $"/api/v1/tenant/licences/{id}", new { ownerUserId = Guid.NewGuid() })));

        var withdrawn = await Json(await Patch(admin, $"/api/v1/tenant/licences/{id}", new { withdrawnOn = "2026-06-30" }, 1), HttpStatusCode.OK);
        Assert.Equal("2026-06-30", withdrawn.GetProperty("withdrawnOn").GetString());
        Assert.Equal("stale_write", await Code(await Patch(admin, $"/api/v1/tenant/licences/{id}", new { number = "CERT-43" }, 1)));
        var row = (await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/tenant/org-units?limit=100", Ct)).GetProperty("items").EnumerateArray()
            .Single(u => u.GetProperty("id").GetGuid() == entityId);
        Assert.Equal(id, Assert.Single(row.GetProperty("licences").EnumerateArray()).GetProperty("id").GetGuid());

        var audit = await app.Db(db => db.AuditEvents.Where(a => a.SubjectId == id).OrderBy(a => a.Id).Select(a => new { a.Action, a.Before, a.After }).ToListAsync(Ct));
        Assert.Equal(["licence.created", "licence.updated"], audit.Select(a => a.Action));
        Assert.Contains("\"rewritten\": [\"scopeStatement\"]", audit[0].After);
        Assert.DoesNotContain("Information security", audit[0].After);
        Assert.Contains("\"withdrawnOn\": null", audit[1].Before);
        Assert.Contains("\"withdrawnOn\": \"2026-06-30\"", audit[1].After);
        // No obligation, scope row or applicability changed: the only writes are the organisation's own.
        Assert.Equal(["licence.created", "licence.updated", "org_unit.created"],
            (await app.Db(db => db.AuditEvents.Where(a => a.ActorId == admin.Id).Select(a => a.Action).Distinct().ToListAsync(Ct))).Order());
    }

    // --- The public registers ---

    /// <summary>Retires every active unit an earlier test made for the mock's Example Group, so each test starts from none.</summary>
    private async Task Fresh()
    {
        var leis = MockRegisters.Companies.Select(c => c.Lei).ToList();
        await app.Db(db => db.OrgUnits.Where(u => u.Active && (leis.Contains(u.Lei) || u.OrgNumber == BankNumber))
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.Active, false), Ct));
    }

    /// <summary>A legal entity with the mock register's facts on it, read yesterday.</summary>
    private async Task<(Guid Unit, Guid Entry)> Registered(Person admin, string number)
    {
        var company = MockRegisters.Companies.Single(c => c.RegistrationNumber == number);
        var unit = (await Json(await admin.Client.PostAsJsonAsync("/api/v1/tenant/org-units", new
        {
            kind = "legal_entity", name = company.Name, orgNumber = number, lei = company.Lei, countryCode = "SE",
        }, Ct), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var read = (await scope.ServiceProvider.GetRequiredService<IRegisters>().LicenceFacts("fi", number, null, Ct))!;
        var facts = await RegisterReading.FactsOf(db, "fi", read, Ct);
        var yesterday = DateTime.UtcNow.AddDays(-1);
        var entry = new RegisterEntry
        {
            Id = Guid.CreateVersion7(), OrgUnitId = unit, AuthorityId = await db.Authorities.Where(a => a.Key == "fi").Select(a => a.Id).SingleAsync(Ct),
            Facts = RegisterReading.Stored(facts), SourceUrl = read.SourceUrl, ReadAt = yesterday, ChangedAt = yesterday, Version = 1,
        };
        db.RegisterEntries.Add(entry);
        await db.SaveChangesAsync(Ct);
        return (unit, entry.Id);
    }

    private async Task RunLookup(Guid lookupId)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var started = await db.AuditEvents.SingleAsync(a => a.SubjectId == lookupId && a.Action == "register_lookup.started", Ct);
        var evt = await db.OutboxEvents.SingleAsync(o => o.AuditEventId == started.Id && o.Topic == RegisterLookupLogic.Topic, Ct);
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        foreach (var handler in scope.ServiceProvider.GetServices<IOutboxHandler>().Where(h => h.Topics.Contains(evt.Topic)))
            await handler.Handle(evt, Ct);
        await tx.CommitAsync(Ct);
    }

    private async Task RunRecheck()
    {
        using var scope = app.Services.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<RegistersSettings>() with { RecheckHour = DateTime.UtcNow.Hour };
        // As the scheduler runs it: with no transaction around it.
        await ActivatorUtilities.CreateInstance<RegisterRecheck>(scope.ServiceProvider, settings).Run(Ct);
    }

    [Fact]
    public async Task TEN_S13_the_legal_entities_are_filled_in_from_the_public_registers()
    {
        await Fresh();
        var admin = await app.Person("admin");
        var bank = (await Json(await admin.Client.PostAsJsonAsync("/api/v1/tenant/org-units",
            new { kind = "legal_entity", name = "Example Bank AB", orgNumber = BankNumber, countryCode = "SE" }, Ct), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var reader = await app.Person("reader");
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.Client.PostAsJsonAsync("/api/v1/tenant/register-lookups", new { query = BankNumber }, Ct)).StatusCode);
        Assert.Equal("invalid_query", await Code(await admin.Client.PostAsJsonAsync("/api/v1/tenant/register-lookups", new { query = "Example Bank AB, Sweden" }, Ct)));

        var started = await Json(await admin.Client.PostAsJsonAsync("/api/v1/tenant/register-lookups", new { query = $" {BankNumber} " }, Ct), HttpStatusCode.Accepted);
        Assert.Equal("queued", started.GetProperty("status").GetString());
        Assert.Equal("lookup_in_progress", await Code(await admin.Client.PostAsJsonAsync("/api/v1/tenant/register-lookups", new { query = BankNumber }, Ct)));
        var lookupId = started.GetProperty("id").GetGuid();
        Assert.Equal("lookup_not_done", await Code(await admin.Client.PostAsJsonAsync($"/api/v1/tenant/register-lookups/{lookupId}/apply", new { leis = new[] { FondLei } }, Ct)));
        await RunLookup(lookupId);

        var done = await admin.Client.GetFromJsonAsync<JsonElement>($"/api/v1/tenant/register-lookups/{lookupId}", Ct);
        Assert.Equal("succeeded", done.GetProperty("status").GetString());
        var found = done.GetProperty("entities").EnumerateArray().ToDictionary(e => e.GetProperty("name").GetString()!);
        Assert.Equal(["Example Bank AB", "Example Fonder AB", "Example Liv Försäkring AB", "Example Holding AB", "Example Pank AS"], found.Keys);
        Assert.Equal(bank, found["Example Bank AB"].GetProperty("existingOrgUnitId").GetGuid());
        Assert.True(found["Example Fonder AB"].GetProperty("preselected").GetBoolean());
        Assert.True(found["Example Liv Försäkring AB"].GetProperty("preselected").GetBoolean());
        Assert.False(found["Example Holding AB"].GetProperty("preselected").GetBoolean());
        Assert.Equal(JsonValueKind.Null, found["Example Pank AS"].GetProperty("authority").ValueKind);
        var bankFacts = found["Example Bank AB"].GetProperty("facts");
        Assert.Equal("Bankaktiebolag", bankFacts.GetProperty("mainBusiness").GetString());
        Assert.Equal(["Värdepappersbolag", "Försäkringsdistribution", "Medelstort institut"], bankFacts.GetProperty("otherBusinesses").EnumerateArray().Select(b => b.GetString()));
        Assert.Equal(["dk", "no"], bankFacts.GetProperty("branches").EnumerateArray().Select(b => b.GetProperty("jurisdiction").GetString()));
        Assert.Equal(["IM_MR_SA"], found["Example Bank AB"].GetProperty("unmapped").EnumerateArray().Select(u => u.GetString()));
        Assert.Equal("fund_company", found["Example Fonder AB"].GetProperty("entityType").GetProperty("key").GetString());

        Assert.Equal("unknown_lei", await Code(await admin.Client.PostAsJsonAsync($"/api/v1/tenant/register-lookups/{lookupId}/apply", new { leis = new[] { "549300NOTFOUND000099" } }, Ct)));
        var applied = await Json(await admin.Client.PostAsJsonAsync($"/api/v1/tenant/register-lookups/{lookupId}/apply",
            new { leis = new[] { MockRegisters.MockRoot, FondLei, LivLei } }, Ct), HttpStatusCode.OK);
        Assert.Equal(2, applied.GetProperty("created").GetInt32());
        Assert.Equal(1, applied.GetProperty("linked").GetInt32());
        var units = applied.GetProperty("orgUnits").EnumerateArray().ToList();
        Assert.Equal(bank, units[0].GetProperty("id").GetGuid());
        Assert.All(units.Skip(1), u =>
        {
            Assert.Equal(bank, u.GetProperty("parentId").GetGuid());
            Assert.Equal("SE", u.GetProperty("countryCode").GetString());
        });
        Assert.Equal("fund_company", units[1].GetProperty("entityTerm").GetProperty("key").GetString());
        Assert.Equal("556000-0003", units[1].GetProperty("orgNumber").GetString());
        var unitIds = units.Select(u => u.GetProperty("id").GetGuid()).ToList();
        Assert.Equal(0, await app.Db(db => db.Licences.CountAsync(l => unitIds.Contains(l.OrgUnitId), Ct)));
        var entryIds = await app.Db(db => db.RegisterEntries.Where(e => unitIds.Contains(e.OrgUnitId)).Select(e => (Guid?)e.Id).ToListAsync(Ct));
        Assert.Equal(3, entryIds.Count);
        var actions = await app.Db(db => db.AuditEvents.Where(a => a.ActorId == admin.Id || a.SubjectId == lookupId).Select(a => a.Action).ToListAsync(Ct));
        Assert.Equal(3, actions.Count(a => a == "org_unit.created"));
        Assert.Equal(3, actions.Count(a => a == "register_entry.created"));
        Assert.DoesNotContain(actions, a => a.StartsWith("footprint", StringComparison.Ordinal) || a.StartsWith("licence", StringComparison.Ordinal));
        Assert.Contains("register_lookup.finished", actions);
        Assert.Contains("register_lookup.applied", actions);

        // Applying again links rather than adds.
        var again = await Json(await admin.Client.PostAsJsonAsync($"/api/v1/tenant/register-lookups/{lookupId}/apply",
            new { leis = new[] { FondLei } }, Ct), HttpStatusCode.OK);
        Assert.Equal((0, 1), (again.GetProperty("created").GetInt32(), again.GetProperty("linked").GetInt32()));

        var missing = await Json(await admin.Client.PostAsJsonAsync("/api/v1/tenant/register-lookups", new { query = "556000-0404" }, Ct), HttpStatusCode.Accepted);
        await RunLookup(missing.GetProperty("id").GetGuid());
        var failed = await admin.Client.GetFromJsonAsync<JsonElement>($"/api/v1/tenant/register-lookups/{missing.GetProperty("id").GetGuid()}", Ct);
        Assert.Equal(("failed", "lookup_not_found"), (failed.GetProperty("status").GetString(), failed.GetProperty("error").GetString()));
    }

    [Fact]
    public async Task TEN_S14_the_nightly_re_read_refreshes_the_register_facts_and_nothing_else()
    {
        await Fresh();
        var admin = await app.Person("admin");
        var (unit, entryId) = await Registered(admin, BankNumber);
        var mock = (MockRegisters)app.Services.GetRequiredService<IRegisters>();
        var read = (await mock.LicenceFacts("fi", BankNumber, null, Ct))!;
        const string Added = "Tillstånd att ge ut elektroniska pengar";
        try
        {
            mock.Override(BankNumber, () => read with { Licences = [.. read.Licences, new RegisterLicence(Added, new DateOnly(2026, 12, 1))] });
            var unitBefore = await app.Db(db => db.OrgUnits.Where(u => u.Id == unit).Select(u => u.Version).SingleAsync(Ct));
            await RunRecheck();
            var entry = await app.Db(db => db.RegisterEntries.SingleAsync(e => e.Id == entryId, Ct));
            Assert.Equal(2, entry.Version);
            Assert.True(entry.ReadAt > DateTime.UtcNow.AddHours(-1));
            Assert.Contains(RegisterReading.Read(entry.Facts).Licences, l => l.Text == Added);
            var changed = await app.Db(db => db.AuditEvents.SingleAsync(a => a.SubjectId == entryId && a.Action == "register_entry.changed", Ct));
            Assert.Contains(Added, JsonElement.Parse(changed.After).GetProperty("licencesAdded")[0].GetString());
            Assert.Equal(unitBefore, await app.Db(db => db.OrgUnits.Where(u => u.Id == unit).Select(u => u.Version).SingleAsync(Ct)));
            Assert.Equal(0, await app.Db(db => db.Licences.CountAsync(l => l.OrgUnitId == unit, Ct)));
            Assert.Equal(["register_entry.changed"], await app.Db(db => db.AuditEvents.Where(a => a.ActorType == "system" && a.ActorLabel == "register re-read"
                && a.SubjectId == entryId).Select(a => a.Action).ToListAsync(Ct)));

            // A register that cannot be reached leaves the stored facts and the read date as they were.
            var yesterday = DateTime.UtcNow.AddDays(-1);
            await app.Db(db => db.RegisterEntries.Where(e => e.Id == entryId).ExecuteUpdateAsync(e => e.SetProperty(x => x.ReadAt, yesterday), Ct));
            mock.Override(BankNumber, () => throw new RegisterUnavailable("down"));
            await RunRecheck();
            var kept = await app.Db(db => db.RegisterEntries.SingleAsync(e => e.Id == entryId, Ct));
            Assert.Equal((2, entry.Facts), (kept.Version, kept.Facts));
            Assert.True(kept.ReadAt < DateTime.UtcNow.AddHours(-12));

            // Unchanged facts move the read date with an audit event of their own.
            mock.Override(BankNumber, () => read with { Licences = [.. read.Licences, new RegisterLicence(Added, new DateOnly(2026, 12, 1))] });
            await RunRecheck();
            Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.SubjectId == entryId && a.Action == "register_entry.read", Ct)));
        }
        finally
        {
            mock.Reset(BankNumber);
        }
    }

    [Fact]
    public async Task TEN_S15_each_line_of_a_legal_entitys_register_facts_names_the_scope_it_brings()
    {
        await Fresh();
        var admin = await app.Person("admin");
        var (bank, entryId) = await Registered(admin, BankNumber);
        var (fond, _) = await Registered(admin, "556000-0003");
        var reader = await app.Person("reader");

        async Task<JsonElement> Entry(Guid unit) => (await reader.Client.GetFromJsonAsync<JsonElement>("/api/v1/tenant/org-units?limit=100", Ct))
            .GetProperty("items").EnumerateArray().Single(u => u.GetProperty("id").GetGuid() == unit).GetProperty("registerEntry");
        var entry = await Entry(bank);
        Assert.Equal("fi", entry.GetProperty("authority").GetProperty("key").GetString());
        var mapped = entry.GetProperty("mapped").EnumerateArray().ToDictionary(m => m.GetProperty("line").GetString()!, m => m.GetProperty("terms").EnumerateArray().ToList());
        Assert.Equal(["bank", "banking", "card_acquiring", "card_issuing", "custody", "payments"],
            mapped["Bankaktiebolag"].Select(t => t.GetProperty("key").GetString()).Order());
        Assert.All(mapped["Bankaktiebolag"], t => Assert.False(string.IsNullOrEmpty(t.GetProperty("label").GetString())));
        Assert.Contains(mapped["Bankaktiebolag"], t => t.GetProperty("key").GetString() == "bank" && t.GetProperty("dimension").GetString() == "legal_entity");
        var advice = mapped.Single(m => m.Key.StartsWith("Investeringsrådgivning", StringComparison.Ordinal)).Value;
        Assert.Equal(["advice", "securities"], advice.Select(t => t.GetProperty("key").GetString()).Order());
        Assert.Equal(["IM_MR_SA"], entry.GetProperty("unmapped").EnumerateArray().Select(u => u.GetString()));
        Assert.DoesNotContain("Medelstort institut", mapped.Keys);
        Assert.Contains(Assert.Single((await Entry(fond)).GetProperty("mapped").EnumerateArray(), m => m.GetProperty("line").GetString() == "Fondbolag")
            .GetProperty("terms").EnumerateArray(), t => t.GetProperty("key").GetString() == "fund_company");
        Assert.False(await app.Db(db => db.AuditEvents.AnyAsync(a => a.ActorId == reader.Id, Ct)));

        // A company the register no longer lists brings nothing.
        await app.Db(async db =>
        {
            var row = await db.RegisterEntries.AsTracking().SingleAsync(e => e.Id == entryId, Ct);
            row.Facts = RegisterReading.Stored(RegisterReading.Read(row.Facts) with { Listed = false });
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Empty((await Entry(bank)).GetProperty("mapped").EnumerateArray());
    }
}
