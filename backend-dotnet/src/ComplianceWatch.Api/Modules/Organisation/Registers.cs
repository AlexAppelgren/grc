using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ComplianceWatch.Modules.Organisation;

/// <summary>
/// The public registers seam (TEN-07, TEN-08, FP-05; PUBLIC_REGISTERS.md 5.3): a bank's
/// companies from GLEIF, and a Swedish company's licences and branches from Finansinspektionen,
/// with the EBA's register answering a credit institution's branches when FI's pages cannot be
/// read (D-126). Both registers are untrusted: a record or file not in the shape recorded in
/// Verification_Log.md, a network failure, a status but 200 or a body over the cap raises
/// <see cref="RegisterUnavailable"/> rather than guessing. Nothing here logs a query, a number or
/// a name: a read logs its provider and elapsed time.
/// </summary>
internal interface IRegisters
{
    /// <summary>The authorities, by library key, whose register this adapter reads licences from.</summary>
    IReadOnlySet<string> Authorities { get; }

    /// <summary>The companies an LEI or a registration number names; empty when none is.</summary>
    Task<List<LeiCompany>> Find(string query, CancellationToken ct);

    /// <summary>The companies directly under <paramref name="lei"/>; no funds, no branches. No page is asked for after <paramref name="deadline"/>.</summary>
    Task<List<LeiCompany>> Children(string lei, long? deadline, CancellationToken ct);

    /// <summary>The authority's register on one company, or null when it has no such company.</summary>
    Task<LicenceFacts?> LicenceFacts(string authorityKey, string registrationNumber, long? deadline, CancellationToken ct);
}

/// <summary>A company as GLEIF records it; <c>Country</c> is the ISO 3166 alpha-2 part of its jurisdiction, or empty.</summary>
internal sealed record LeiCompany(string Lei, string Name, string RegistrationNumber, string Country, string? ParentLei, string LeiStatus);

internal sealed record RegisterLicence(string Text, DateOnly? GrantedOn);

internal sealed record RegisterBranch(string Name, string CountryName);

/// <summary>
/// What a supervisor's register holds on one company. <c>OtherBusinesses</c> is the register's
/// own comma-joined text, kept whole: a business name may hold a comma itself. BranchesRead is
/// false when the branches could not be read, which says nothing about whether it has any.
/// </summary>
internal sealed record LicenceFacts(string Name, string RegistrationNumber, string Lei, string MainBusiness, string OtherBusinesses,
    IReadOnlyList<RegisterLicence> Licences, IReadOnlyList<RegisterBranch> Branches, string SourceUrl, bool BranchesRead = true);

/// <summary>A register could not be read, or what it sent is not what it publishes.</summary>
internal class RegisterUnavailable(string message) : Exception(message);

/// <summary>A 404: what a single record's address answers when there is no such record.</summary>
internal sealed class RegisterNotFound() : RegisterUnavailable("no such record");

/// <summary>The Django settings of the public registers, same names, defaults and bounds.</summary>
internal sealed record RegistersSettings(string GleifUrl, string FiUrl, string EbaUrl, int TimeoutSeconds, int MaxBytes, int MaxEntities,
    int MaxBranches, int RecheckHour, int JobSeconds, int LookupsPerHour)
{
    public static RegistersSettings Load(IConfiguration config)
    {
        static string Url(IConfiguration config, string key, string fallback)
        {
            var value = config[key] is { Length: > 0 } raw ? raw : fallback;
            if (!value.StartsWith("https://", StringComparison.Ordinal)) throw new InvalidOperationException($"{key} must be an https address");
            return value.TrimEnd('/');
        }
        return new RegistersSettings(
            Url(config, "REGISTERS_GLEIF_URL", "https://api.gleif.org/api/v1"),
            Url(config, "REGISTERS_FI_URL", "https://www.fi.se/sv/vara-register/foretagsregistret"),
            Url(config, "REGISTERS_EBA_URL", "https://euclid.eba.europa.eu/register"),
            Env.Int(config, "REGISTERS_TIMEOUT_SECONDS", 10, 1, 120),
            Env.Int(config, "REGISTERS_MAX_BYTES", 2_000_000, 10_000, 50_000_000),
            Env.Int(config, "REGISTERS_MAX_ENTITIES", 100, 1, 500),
            Env.Int(config, "REGISTERS_MAX_BRANCHES", 40, 0, 200),
            Env.Int(config, "REGISTERS_RECHECK_HOUR", 3, 0, 23),
            Env.Int(config, "REGISTERS_JOB_SECONDS", 300, 30, 3600),
            Env.Int(config, "REGISTERS_LOOKUPS_PER_HOUR", 10, 1, 100));
    }
}

internal static partial class RegisterText
{
    public const int NameMax = 200;
    public const int TextMax = 1000;

    [GeneratedRegex("^[A-Z0-9]{18}[0-9]{2}$")]
    public static partial Regex Lei();

    [GeneratedRegex("^[0-9A-Za-z][0-9A-Za-z\\- ]{3,30}$")]
    public static partial Regex RegistrationNumber();

    public static string Digits(string value) => string.Concat(value.Where(char.IsAsciiDigit));

    /// <summary>A deadline in <see cref="Environment.TickCount64"/> milliseconds, <paramref name="seconds"/> from now.</summary>
    public static long DeadlineIn(int seconds) => Environment.TickCount64 + seconds * 1000L;

    /// <summary>Refuse to read another page once the job's deadline has passed (REGISTERS_JOB_SECONDS), checked before each page.</summary>
    public static void InTime(long? deadline)
    {
        if (deadline is { } at && Environment.TickCount64 > at) throw new RegisterUnavailable("the registers took longer than REGISTERS_JOB_SECONDS");
    }

    /// <summary>Text from a register as one line: no control or format character (a bidi override can make a name read as another), white space collapsed, at most <paramref name="cap"/> characters.</summary>
    public static string Clean(string value, int cap)
    {
        var kept = new StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes())
            if (Rune.IsWhiteSpace(rune) || Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format))
                kept.Append(rune);
        var line = string.Join(' ', kept.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var runes = line.EnumerateRunes().ToList();
        return runes.Count <= cap ? line : string.Concat(runes.Take(cap).Select(r => r.ToString()));
    }

    public static string Clean(JsonElement value, int cap) =>
        value.ValueKind == JsonValueKind.String ? Clean(value.GetString()!, cap) : throw new RegisterUnavailable("a register sent a value that is not text");

    public static string FiSource(RegistersSettings settings, string registrationNumber) =>
        $"{settings.FiUrl}/index?query={Uri.EscapeDataString(registrationNumber)}&format=csv";

    public static void RequireNumber(string registrationNumber)
    {
        if (!RegistrationNumber().IsMatch(registrationNumber))
            throw new ArgumentException("a registration number is 4 to 31 letters, digits, hyphens and spaces");
    }
}

/// <summary>
/// Reads only the configured hosts, over https, through <see cref="Open"/>: a timeout, no
/// redirects (the named client refuses them), a byte cap and a fixed user agent.
/// </summary>
internal sealed partial class LiveRegisters(IHttpClientFactory clients, RegistersSettings settings, ILogger<LiveRegisters> log) : IRegisters
{
    public const string Client = "registers";

    /// <summary>
    /// The registers' way out. With EGRESS_PROXY_URL set, as in SEB's environment where nothing
    /// else leaves, every lookup goes through that proxy, which lets the worker reach the register
    /// hosts and no other. Without it (a developer's machine) the client connects as the machine does.
    /// A redirect is never followed.
    /// </summary>
    internal static SocketsHttpHandler Handler(string egressProxyUrl) => egressProxyUrl.Length == 0
        ? new SocketsHttpHandler { AllowAutoRedirect = false }
        : new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = true, Proxy = new System.Net.WebProxy(egressProxyUrl) };
    private const string UserAgent = "bleqq-registers/1";
    private const int GleifPageSize = 100;
    private const int DetailCandidates = 5;
    private static readonly string[] FiHeader = ["Namn", "Org.nummer", "LEI kod", "Huvudverksamhet", "Övriga verksamheter", "Tillstånd 1", "Tillstånd 2", "Tillstånd 3", "et.c."];

    public IReadOnlySet<string> Authorities { get; } = new HashSet<string> { "fi" };

    [GeneratedRegex("^[A-Z]{2}$")]
    private static partial Regex Country();

    [GeneratedRegex("^[A-Z_]{1,20}$")]
    private static partial Regex Status();

    [GeneratedRegex(@"(?:^|/)details\?id=(\d{1,12})(?:&|$)")]
    private static partial Regex DetailsLink();

    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2}) -\s*(.*)$", RegexOptions.Singleline)]
    private static partial Regex LicenceCell();

    // A page of unclosed comments costs this pattern quadratic time, so one match is bounded.
    [GeneratedRegex("<!--.*?-->|<[!?][^>]*>|<(/?)([a-zA-Z][a-zA-Z0-9]*)([^>]*)>", RegexOptions.Singleline, matchTimeoutMilliseconds: 2000)]
    private static partial Regex Tag();

    [GeneratedRegex("""href\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s>]+))""", RegexOptions.IgnoreCase)]
    private static partial Regex Href();

    // --- The network: one function, the only one that leaves the machine ---
    private bool Allowed(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return false;
        return new[] { settings.GleifUrl, settings.FiUrl, settings.EbaUrl }.Any(b => new Uri(b).Authority == uri.Authority);
    }

    private async Task<byte[]> Open(string url, CancellationToken ct)
    {
        if (!Allowed(url)) throw new RegisterUnavailable("only the configured registers are read");
        var started = Stopwatch.GetTimestamp();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd(UserAgent);
            using var response = await clients.CreateClient(Client).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode == HttpStatusCode.NotFound) throw new RegisterNotFound();
            if (response.StatusCode != HttpStatusCode.OK) throw new RegisterUnavailable($"a register answered {(int)response.StatusCode}");
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var body = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                body.Write(chunk, 0, read);
                if (body.Length > settings.MaxBytes) throw new RegisterUnavailable("a register sent more than REGISTERS_MAX_BYTES");
            }
            return body.ToArray();
        }
        catch (HttpRequestException)
        {
            throw new RegisterUnavailable("a register could not be reached");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new RegisterUnavailable("a register did not answer in time");
        }
        finally
        {
            log.LogInformation("register read {Provider} {ElapsedMs}", "live", (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    // --- GLEIF ---
    private static JsonElement Json(byte[] body)
    {
        try
        {
            return JsonElement.Parse(body);
        }
        catch (JsonException)
        {
            throw new RegisterUnavailable("a register sent something that is not JSON");
        }
    }

    private static LeiCompany Company(JsonElement record, string? parentLei)
    {
        try
        {
            var attributes = record.GetProperty("attributes");
            var entity = attributes.GetProperty("entity");
            var lei = attributes.GetProperty("lei").GetString();
            var jurisdiction = entity.TryGetProperty("jurisdiction", out var j) && j.ValueKind == JsonValueKind.String ? j.GetString()! : "";
            var status = attributes.GetProperty("registration").GetProperty("status").GetString();
            var name = RegisterText.Clean(entity.GetProperty("legalName").GetProperty("name"), RegisterText.NameMax);
            var number = entity.TryGetProperty("registeredAs", out var r) && r.ValueKind != JsonValueKind.Null ? RegisterText.Clean(r, 40) : "";
            if (lei is null || !RegisterText.Lei().IsMatch(lei) || status is null || !Status().IsMatch(status) || name.Length == 0)
                throw new RegisterUnavailable("GLEIF sent a record of another shape");
            var country = jurisdiction.Split('-')[0].ToUpperInvariant();
            return new LeiCompany(lei, name, number, Country().IsMatch(country) ? country : "", parentLei, status);
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException)
        {
            throw new RegisterUnavailable("GLEIF sent a record of another shape");
        }
    }

    private static JsonElement.ArrayEnumerator Records(JsonElement document) =>
        document.ValueKind == JsonValueKind.Object && document.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
            ? data.EnumerateArray() : throw new RegisterUnavailable("GLEIF sent a list of another shape");

    private static string? Category(JsonElement record)
    {
        try
        {
            var category = record.GetProperty("attributes").GetProperty("entity").GetProperty("category");
            return category.ValueKind == JsonValueKind.String ? category.GetString() : null;
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException)
        {
            throw new RegisterUnavailable("GLEIF sent a record of another shape");
        }
    }

    public async Task<List<LeiCompany>> Find(string query, CancellationToken ct)
    {
        query = query.Trim();
        if (RegisterText.Lei().IsMatch(query.ToUpperInvariant()))
        {
            byte[] body;
            try
            {
                body = await Open($"{settings.GleifUrl}/lei-records/{query.ToUpperInvariant()}", ct);
            }
            catch (RegisterNotFound)
            {
                return [];
            }
            var document = Json(body);
            if (document.ValueKind != JsonValueKind.Object || !document.TryGetProperty("data", out var data))
                throw new RegisterUnavailable("GLEIF sent a record of another shape");
            return [Company(data, null)];
        }
        RegisterText.RequireNumber(query);
        var address = $"{settings.GleifUrl}/lei-records?filter%5Bentity.registeredAs%5D={Uri.EscapeDataString(query)}&page%5Bsize%5D=10";
        return Records(Json(await Open(address, ct))).Select(record => Company(record, null)).ToList();
    }

    public async Task<List<LeiCompany>> Children(string lei, long? deadline, CancellationToken ct)
    {
        if (!RegisterText.Lei().IsMatch(lei)) throw new ArgumentException("an LEI is 20 letters and digits, ending in two digits");
        var found = new List<LeiCompany>();
        int page = 1, last = 1;
        while (page <= last && found.Count < settings.MaxEntities)
        {
            RegisterText.InTime(deadline);
            var document = Json(await Open(
                $"{settings.GleifUrl}/lei-records/{lei}/direct-children?page%5Bsize%5D={GleifPageSize}&page%5Bnumber%5D={page}", ct));
            var records = Records(document).ToList();
            found.AddRange(records.Where(record => Category(record) == "GENERAL").Select(record => Company(record, lei)));
            try
            {
                var lastPage = document.GetProperty("meta").GetProperty("pagination").GetProperty("lastPage");
                last = lastPage.ValueKind == JsonValueKind.Number && lastPage.TryGetInt32(out var n) ? n
                    : throw new RegisterUnavailable("GLEIF sent a list of another shape");
            }
            catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException)
            {
                throw new RegisterUnavailable("GLEIF sent a list of another shape");
            }
            // An empty page ends the list whatever lastPage claims.
            page = records.Count > 0 ? page + 1 : last + 1;
        }
        return found;
    }

    // --- Finansinspektionen ---
    public async Task<LicenceFacts?> LicenceFacts(string authorityKey, string registrationNumber, long? deadline, CancellationToken ct)
    {
        if (!Authorities.Contains(authorityKey)) throw new ArgumentException("no register is read for that authority");
        RegisterText.RequireNumber(registrationNumber);
        var wanted = RegisterText.Digits(registrationNumber);
        if (wanted.Length == 0) return null;
        RegisterText.InTime(deadline);
        var source = RegisterText.FiSource(settings, registrationNumber);
        var row = FiRows(await Open(source, ct)).FirstOrDefault(r => RegisterText.Digits(r[1]) == wanted);
        if (row is null) return null;
        var licences = row.Skip(5).Select(Licence).OfType<RegisterLicence>().ToList();
        // FI's company pages may refuse a scripted read while its export answers, so an
        // unreadable page costs the branches, never the licences. The EBA's register then
        // answers a credit institution's branches by LEI (D-126); failing that, the branches
        // are unknown, never reported as none.
        IReadOnlyList<RegisterBranch> branches;
        var branchesRead = true;
        try
        {
            branches = await Branches(registrationNumber, wanted, deadline, ct);
        }
        catch (RegisterUnavailable)
        {
            try
            {
                RegisterText.InTime(deadline);
                branches = await EbaBranches(RegisterText.Clean(row[2], 20), ct);
            }
            catch (RegisterUnavailable)
            {
                log.LogWarning("register branch pages unreadable {Provider}", "live");
                (branches, branchesRead) = ([], false);
            }
        }
        return new LicenceFacts(RegisterText.Clean(row[0], RegisterText.NameMax), RegisterText.Clean(row[1], 40), RegisterText.Clean(row[2], 20),
            RegisterText.Clean(row[3], RegisterText.NameMax), RegisterText.Clean(row[4], RegisterText.TextMax), licences, branches, source, branchesRead);
    }

    /// <summary>The data rows of FI's export, each at least the five fixed columns, or unavailable when the file is not the one FI publishes.</summary>
    private static List<string[]> FiRows(byte[] body)
    {
        string text;
        try
        {
            text = new UTF8Encoding(false, true).GetString(body);
        }
        catch (DecoderFallbackException)
        {
            throw new RegisterUnavailable("FI's register sent a file that does not read");
        }
        var rows = Csv(text.TrimStart('﻿')).Where(r => r.Length > 0).ToList();
        if (rows.Count == 0 || !rows[0].SequenceEqual(FiHeader) || rows.Skip(1).Any(r => r.Length < 5))
            throw new RegisterUnavailable("FI's register changed its format");
        return rows.Skip(1).ToList();
    }

    /// <summary>`;`-separated rows with double-quoted fields, as Python's csv reader reads them.</summary>
    private static IEnumerable<string[]> Csv(string text)
    {
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false, any = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
                continue;
            }
            switch (c)
            {
                case '"' when field.Length == 0: quoted = true; any = true; break;
                case ';': row.Add(field.ToString()); field.Clear(); any = true; break;
                case '\r': break;
                case '\n':
                    if (any || field.Length > 0) row.Add(field.ToString());
                    yield return row.ToArray();
                    row.Clear(); field.Clear(); any = false;
                    break;
                default: field.Append(c); any = true; break;
            }
        }
        if (any || field.Length > 0) row.Add(field.ToString());
        if (row.Count > 0) yield return row.ToArray();
    }

    private static RegisterLicence? Licence(string cell)
    {
        cell = cell.Trim();
        DateOnly? granted = null;
        if (LicenceCell().Match(cell) is { Success: true } match
            && DateOnly.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            (granted, cell) = (day, match.Groups[2].Value);
        var text = RegisterText.Clean(cell, RegisterText.TextMax);
        return text.Length > 0 ? new RegisterLicence(text, granted) : null;
    }

    /// <summary>One run of text on a page: whether it is a heading or a label (dt), and the id of the details link it sits in.</summary>
    internal sealed record Line(string Text, bool Heading, bool Label, string? Link);

    /// <summary>A page as its lines of text; scripts and styles are skipped and nothing is executed. A page that takes too long to read is unavailable.</summary>
    internal static List<Line> Page(byte[] body)
    {
        try
        {
            return Lines(body);
        }
        catch (RegexMatchTimeoutException)
        {
            throw new RegisterUnavailable("FI's register sent a page that does not read");
        }
    }

    private static List<Line> Lines(byte[] body)
    {
        string html;
        try
        {
            html = new UTF8Encoding(false, true).GetString(body);
        }
        catch (DecoderFallbackException)
        {
            throw new RegisterUnavailable("FI's register sent a page that does not read");
        }
        var lines = new List<Line>();
        int skip = 0, heading = 0, at = 0;
        var label = false;
        string? link = null;
        void Text(string raw)
        {
            var text = RegisterText.Clean(WebUtility.HtmlDecode(raw), RegisterText.TextMax);
            if (text.Length > 0 && skip == 0) lines.Add(new Line(text, heading > 0, label, link));
        }
        foreach (Match tag in Tag().Matches(html))
        {
            Text(html[at..tag.Index]);
            at = tag.Index + tag.Length;
            if (!tag.Groups[2].Success) continue;
            var name = tag.Groups[2].Value.ToLowerInvariant();
            var closing = tag.Groups[1].Value == "/";
            var isHeading = name.Length == 2 && name[0] == 'h' && name[1] is >= '1' and <= '6';
            if (name is "script" or "style") skip = closing ? Math.Max(skip - 1, 0) : skip + 1;
            else if (isHeading) (heading, label) = closing ? (Math.Max(heading - 1, 0), label) : (heading + 1, false);
            else if (name == "dt") label = !closing;
            else if (name == "dd" && !closing) label = false;
            else if (name == "a")
            {
                if (closing) link = null;
                else
                {
                    var href = Href().Match(tag.Groups[3].Value);
                    var value = href.Success ? WebUtility.HtmlDecode(href.Groups[1].Success ? href.Groups[1].Value : href.Groups[2].Success ? href.Groups[2].Value : href.Groups[3].Value) : "";
                    link = DetailsLink().Match(value) is { Success: true } details ? details.Groups[1].Value : null;
                }
            }
        }
        Text(html[at..]);
        return lines;
    }

    /// <summary>The lines under the label up to the next label or heading, or null when the page has no such label.</summary>
    private static List<string>? Value(List<Line> lines, string label)
    {
        var index = lines.FindIndex(l => l.Label && l.Text == label);
        return index < 0 ? null : lines.Skip(index + 1).TakeWhile(l => !l.Label && !l.Heading).Select(l => l.Text).ToList();
    }

    /// <summary>The details links after the heading, up to the next heading, in order.</summary>
    private static List<string> LinksUnder(List<Line> lines, string heading)
    {
        var index = lines.FindIndex(l => l.Heading && l.Text == heading);
        return index < 0 ? [] : lines.Skip(index + 1).TakeWhile(l => !l.Heading).Select(l => l.Link).OfType<string>().Distinct().ToList();
    }

    private string Details(string link) => $"{settings.FiUrl}/details?id={Uri.EscapeDataString(link)}";

    private async Task<List<RegisterBranch>> Branches(string registrationNumber, string wanted, long? deadline, CancellationToken ct)
    {
        RegisterText.InTime(deadline);
        var search = Page(await Open($"{settings.FiUrl}/index?query={Uri.EscapeDataString(registrationNumber)}", ct));
        foreach (var candidate in search.Select(l => l.Link).OfType<string>().Distinct().Take(DetailCandidates).ToList())
        {
            RegisterText.InTime(deadline);
            var page = Page(await Open(Details(candidate), ct));
            var number = Value(page, "Organisationsnummer") ?? throw new RegisterUnavailable("FI's register changed its company page");
            if (number.Count > 0 && RegisterText.Digits(number[0]) == wanted)
            {
                var branches = new List<RegisterBranch>();
                foreach (var link in LinksUnder(page, "Filialer").Take(settings.MaxBranches)) branches.Add(await Branch(link, deadline, ct));
                return branches;
            }
        }
        return [];
    }

    private async Task<RegisterBranch> Branch(string link, long? deadline, CancellationToken ct)
    {
        RegisterText.InTime(deadline);
        var page = Page(await Open(Details(link), ct));
        var headings = page.Where(l => l.Heading).Select(l => l.Text).ToList();
        var after = headings.IndexOf("Företagsregistret") is var i and >= 0 ? headings.Skip(i + 1).ToList() : [];
        var address = Value(page, "Adress");
        if (after.Count == 0 || address is null) throw new RegisterUnavailable("FI's register changed its branch page");
        return new RegisterBranch(RegisterText.Clean(after[0], RegisterText.NameMax), address.Count > 0 ? address[^1] : "");
    }

    /// <summary>
    /// A credit institution's branches in other EEA countries from the EBA's Credit Institutions
    /// Register, each with its host country as the ISO code the EBA writes. No LEI, or not a
    /// credit institution, is unavailable: the register says nothing about it.
    /// </summary>
    private async Task<List<RegisterBranch>> EbaBranches(string lei, CancellationToken ct)
    {
        if (!RegisterText.Lei().IsMatch(lei)) throw new RegisterUnavailable("the EBA's register is read by LEI");
        var document = Json(await Open($"{settings.EbaUrl}/cir-api/relatedEntities/CRD_CRE_INS.{lei}", ct));
        if (document.ValueKind != JsonValueKind.Object || !document.TryGetProperty("children", out var children) || children.ValueKind != JsonValueKind.Array)
            throw new RegisterUnavailable("the EBA's register changed its answer");
        var branches = new List<RegisterBranch>();
        foreach (var child in children.EnumerateArray())
        {
            if (child.ValueKind != JsonValueKind.Object || !child.TryGetProperty("EntityType", out var type) || type.ValueKind != JsonValueKind.String
                || type.GetString() != "CRD_EEA_BRA") continue;
            var facts = new Dictionary<string, JsonElement>();
            if (child.TryGetProperty("Properties", out var properties) && properties.ValueKind == JsonValueKind.Array)
                foreach (var item in properties.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Object))
                    foreach (var property in item.EnumerateObject()) facts[property.Name] = property.Value;
            if (facts.GetValueOrDefault("ENT_NAM") is { ValueKind: JsonValueKind.String } name
                && facts.GetValueOrDefault("ENT_COU_RES") is { ValueKind: JsonValueKind.String } country && Country().IsMatch(country.GetString()!))
                branches.Add(new RegisterBranch(RegisterText.Clean(name.GetString()!, RegisterText.NameMax), country.GetString()!));
        }
        return branches.Take(settings.MaxBranches).ToList();
    }
}

/// <summary>
/// The E2E seed's Example Group, offline and deterministic. <see cref="MockAmbiguous"/> and
/// <see cref="MockUnavailable"/> reach the other branches; <see cref="Override"/> makes every
/// later read of one company's licences answer other facts, null or an exception, until <see cref="Reset"/>.
/// </summary>
internal sealed class MockRegisters(RegistersSettings settings) : IRegisters
{
    public const string MockRoot = "549300EXAMPLEBANK001";
    public const string MockAmbiguous = "556000-9999";
    public const string MockUnavailable = "556000-0666";
    private const string SecuritiesLaw = "lagen [2007:528] om värdepappersmarknaden";
    private const string InsuranceLaw = "försäkringsrörelselagen (2010:2043)";

    public static readonly IReadOnlyList<LeiCompany> Companies =
    [
        new(MockRoot, "Example Bank AB", "556000-0001", "SE", null, "ISSUED"),
        new("549300EXAMPLEFOND002", "Example Fonder AB", "556000-0003", "SE", MockRoot, "ISSUED"),
        new("549300EXAMPLELIVF003", "Example Liv Försäkring AB", "516000-0002", "SE", MockRoot, "ISSUED"),
        new("549300EXAMPLEHOLD004", "Example Holding AB", "556000-0004", "SE", MockRoot, "ISSUED"),
        new("549300EXAMPLEPANK005", "Example Pank AS", "10000005", "EE", MockRoot, "ISSUED"),
    ];

    private static readonly LeiCompany[] Twins =
    [
        new("549300EXAMPLETWIN006", "Example Twin AB", MockAmbiguous, "SE", null, "ISSUED"),
        new("549300EXAMPLETWIN007", "Example Twin Holding AB", MockAmbiguous, "SE", null, "LAPSED"),
    ];

    // digits of the number -> (LEI, main business, other businesses, licences, branches)
    private static readonly Dictionary<string, (string Lei, string Main, string Other, (string Day, string Text)[] Licences, (string Name, string Country)[] Branches)> Facts = new()
    {
        ["5560000001"] = (MockRoot, "Bankaktiebolag", "Värdepappersbolag, Försäkringsdistribution, Medelstort institut",
        [
            ("1995-03-01", "Tillstånd att driva bankrörelse, enligt lag 2004:297 om bank- och finansieringsrörelse"),
            ("2007-11-01", $"Investeringsrådgivning till kund beträffande finansiella instrument, enligt 2 kap. 1 § 5 p. {SecuritiesLaw}"),
            ("2007-11-01", $"Diskretionär portföljförvaltning beträffande finansiella instrument, enligt 2 kap. 1 § 4 p. {SecuritiesLaw}"),
            ("2018-10-01", "Tillstånd att bedriva försäkringsdistribution avseende försäkringsbaserade investeringsprodukter"),
            ("2016-06-26", "IM_MR_SA"),
        ],
        [("Example Bank AB, filial i Danmark", "Danmark"), ("Example Bank AB, filial i Norge", "Norge")]),
        ["5560000003"] = ("549300EXAMPLEFOND002", "Fondbolag", "Auktoriserad AIF-förvaltare",
        [
            ("2001-05-01", "Tillstånd att driva fondverksamhet, enligt lagen (2004:46) om värdepappersfonder"),
            ("2001-05-01", "Diskretionär portföljförvaltning avseende finansiella instrument"),
            ("2014-07-22", "Tillstånd att förvalta alternativa investeringsfonder"),
        ], []),
        ["5160000002"] = ("549300EXAMPLELIVF003", "Riksbolag, livförsäkringar", "",
        [
            ("1992-01-01", $"Koncession, [2 kap. 1 § {InsuranceLaw}]"),
            ("1992-01-01", $"Ia) Livförsäkring (direkt), [2 kap. 12 § {InsuranceLaw}]"),
            ("1992-01-01", $"III. Försäkring anknuten till värdepappersfonder (direkt), [2 kap. 12 § {InsuranceLaw}]"),
        ], []),
    };

    private readonly ConcurrentDictionary<string, Func<LicenceFacts?>> overrides = new();

    public IReadOnlySet<string> Authorities { get; } = new HashSet<string> { "fi" };

    public Task<List<LeiCompany>> Find(string query, CancellationToken ct)
    {
        query = query.Trim();
        var digits = RegisterText.Digits(query);
        var isLei = RegisterText.Lei().IsMatch(query.ToUpperInvariant());
        if (!isLei && digits == RegisterText.Digits(MockUnavailable)) throw new RegisterUnavailable("the mock register is down for this number");
        if (!isLei && digits == RegisterText.Digits(MockAmbiguous)) return Task.FromResult(Twins.ToList());
        return Task.FromResult(Companies
            .Where(c => string.Equals(query, c.Lei, StringComparison.OrdinalIgnoreCase) || (digits.Length > 0 && digits == RegisterText.Digits(c.RegistrationNumber)))
            .Select(c => c with { ParentLei = null }).ToList());
    }

    public Task<List<LeiCompany>> Children(string lei, long? deadline, CancellationToken ct) =>
        Task.FromResult(Companies.Where(c => c.ParentLei == lei).ToList());

    public Task<LicenceFacts?> LicenceFacts(string authorityKey, string registrationNumber, long? deadline, CancellationToken ct)
    {
        if (!Authorities.Contains(authorityKey)) throw new ArgumentException("no register is read for that authority");
        RegisterText.RequireNumber(registrationNumber);
        var key = RegisterText.Digits(registrationNumber);
        if (overrides.TryGetValue(key, out var outcome)) return Task.FromResult(outcome());
        if (!Facts.TryGetValue(key, out var spec)) return Task.FromResult<LicenceFacts?>(null);
        var company = Companies.Single(c => c.Lei == spec.Lei);
        return Task.FromResult<LicenceFacts?>(new LicenceFacts(company.Name, company.RegistrationNumber, spec.Lei, spec.Main, spec.Other,
            spec.Licences.Select(l => new RegisterLicence(l.Text, DateOnly.ParseExact(l.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture))).ToList(),
            spec.Branches.Select(b => new RegisterBranch(b.Name, b.Country)).ToList(), RegisterText.FiSource(settings, company.RegistrationNumber)));
    }

    public void Override(string registrationNumber, Func<LicenceFacts?> outcome) => overrides[RegisterText.Digits(registrationNumber)] = outcome;

    public void Reset(string registrationNumber) => overrides.TryRemove(RegisterText.Digits(registrationNumber), out _);
}
