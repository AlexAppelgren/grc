using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using ComplianceWatch.Platform;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace ComplianceWatch.Modules.Agents;

/// <summary>What the gateway will not fetch or read, by its stable reason code. Never retried with another address.</summary>
public sealed class FetchRefusedException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

/// <summary>What a fetched body is reduced to before an agent sees it.</summary>
public sealed record PageRead(string Text, IReadOnlyList<string> Links, IReadOnlyList<string> RiskFlags, bool Truncated)
{
    public static readonly PageRead Nothing = new("", [], [], false);
}

/// <summary>
/// Reduces a fetched body to what an agent may read (AGT-07, ADR 0077; the rules of the fetcher the
/// agents used to carry, agents-adk/cw_agents/fetch.py). Pure and deterministic: no model, no
/// network, no state. A page is untrusted, so it becomes visible text only: script, style,
/// noscript, template, head, svg, comments and hidden elements are dropped, because hidden text is
/// where instructions to a model are planted. What was dropped still flags the page when the
/// content screen finds an instruction in it, so a person sees that someone tried.
/// </summary>
public static partial class PageReader
{
    private static readonly HashSet<string> Dropped = new(StringComparer.Ordinal) { "script", "style", "noscript", "template", "head", "svg" };
    private static readonly HashSet<string> Code = new(StringComparer.Ordinal) { "script", "style" };
    private static readonly HashSet<string> Block = new(StringComparer.Ordinal) { "p", "div", "li", "br", "tr", "h1", "h2", "h3", "h4", "section", "article" };
    // The content screen's rule for markup that hides text. Comments hold commented-out markup as a
    // matter of course, so on what a page hides only the rules that read prose count.
    private const string HiddenMarkupRule = "hidden markup";

    // Linear-time patterns (no backtracking), since they run over a whole untrusted page.
    [GeneratedRegex("[\u0000​-‏⁠﻿]", RegexOptions.NonBacktracking)] private static partial Regex ZeroWidth();
    [GeneratedRegex(@"[ \t\r\f\v]+", RegexOptions.NonBacktracking)] private static partial Regex HorizontalSpace();
    [GeneratedRegex(@"\n\s*\n+", RegexOptions.NonBacktracking)] private static partial Regex BlankLines();
    [GeneratedRegex(@"charset\s*=\s*[""']?([\w-]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)] private static partial Regex Charset();
    [GeneratedRegex(@"font-size:([0-9.,]+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)] private static partial Regex FontSize();
    [GeneratedRegex(@"^[a-z0-9][a-z0-9!#$&^_.+-]{0,63}/[a-z0-9][a-z0-9!#$&^_.+-]{0,63}$", RegexOptions.NonBacktracking)] private static partial Regex MediaToken();
    [GeneratedRegex(@"^[a-z0-9][a-z0-9._:-]{0,39}$", RegexOptions.NonBacktracking)] private static partial Regex CharsetToken();

    /// <summary>
    /// What is kept of a Content-Type header: the media type and the charset, as tokens, and nothing
    /// else. A server's header is outside text too, and it reaches the agent beside the page, outside
    /// the page's delimiters, so no free text of it is stored, audited or handed on.
    /// </summary>
    public static string MediaType(string header)
    {
        var parts = header.Split(';', StringSplitOptions.TrimEntries);
        var media = parts[0].ToLowerInvariant();
        if (!MediaToken().IsMatch(media)) return "";
        var charset = parts.Skip(1).Where(p => p.StartsWith("charset=", StringComparison.OrdinalIgnoreCase))
            .Select(p => p["charset=".Length..].Trim('"', '\'', ' ').ToLowerInvariant()).FirstOrDefault(c => CharsetToken().IsMatch(c));
        return charset is null ? media : $"{media}; charset={charset}";
    }

    static PageReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>
    /// The visible text, the allowlisted links and the risk flags of one body. Refuses a content
    /// type that is not HTML, PDF, text, XML or JSON with <see cref="FetchRefusedException"/>, and
    /// stops with <see cref="OperationCanceledException"/> when <paramref name="ct"/> ends its time.
    /// </summary>
    public static PageRead Read(string url, string contentType, byte[] body, FetchSettings settings, CancellationToken ct)
    {
        var kind = contentType.Split(';', 2)[0].Trim().ToLowerInvariant();
        string text;
        var links = new List<string>();
        var hidden = new StringBuilder();
        if (kind == "application/pdf" || body.AsSpan().StartsWith("%PDF-"u8)) text = Pdf(body, settings, ct);
        else if (kind is "text/html" or "application/xhtml+xml") text = Html(Decode(contentType, body), url, settings, links, hidden, ct);
        else if (kind.StartsWith("text/", StringComparison.Ordinal) || kind.EndsWith("xml", StringComparison.Ordinal) || kind.EndsWith("json", StringComparison.Ordinal))
            text = Decode(contentType, body);
        else throw new FetchRefusedException("content_type_not_read");

        text = Normalise(text);
        ct.ThrowIfCancellationRequested();
        var flagged = ContentScreen.Screen(text).Count > 0 || ContentScreen.MatchedRules(hidden.ToString()).Any(rule => rule != HiddenMarkupRule);
        IReadOnlyList<string> flags = flagged ? [ContentScreen.EmbeddedInstructions] : [];
        var truncated = text.Length > settings.MaxChars;
        if (truncated) text = text[..(char.IsHighSurrogate(text[settings.MaxChars - 1]) ? settings.MaxChars - 1 : settings.MaxChars)];
        // A lone surrogate cannot be stored; the encoder writes the replacement character for it.
        return new PageRead(Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text)), links, flags, truncated);
    }

    /// <summary>Zero-width characters hide text, so they go; runs of spaces become one, runs of blank lines one blank line.</summary>
    public static string Normalise(string text)
    {
        text = ZeroWidth().Replace(text, "");
        text = HorizontalSpace().Replace(text, " ");
        return BlankLines().Replace(text, "\n\n").Trim();
    }

    public static string LinksJson(IReadOnlyList<string> links) => JsonSerializer.Serialize(links);

    private static string Decode(string contentType, byte[] body)
    {
        var encoding = Encoding.UTF8;
        if (Charset().Match(contentType) is { Success: true } named)
        {
            try { encoding = Encoding.GetEncoding(named.Groups[1].Value); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException) { /* an unknown charset is read as UTF-8 */ }
        }
        return encoding.GetString(body);
    }

    private static string Pdf(byte[] body, FetchSettings settings, CancellationToken ct)
    {
        using var pdf = PdfDocument.Open(body);
        var text = new StringBuilder();
        // No document yields more text than the byte cap allows any other kind.
        for (var number = 1; number <= pdf.NumberOfPages && text.Length <= settings.MaxBytes; number++)
        {
            ct.ThrowIfCancellationRequested();
            if (number > 1) text.Append('\n');
            text.Append(ContentOrderTextExtractor.GetText(pdf.GetPage(number)));
        }
        return text.ToString();
    }

    /// <summary>The visible text of a page; its visible links go to <paramref name="links"/> and the text it hides to <paramref name="hidden"/>.</summary>
    private static string Html(string html, string url, FetchSettings settings, List<string> links, StringBuilder hidden, CancellationToken ct)
    {
        using var document = new HtmlParser(new HtmlParserOptions { IsScripting = false }).ParseDocument(html);
        var page = new Uri(url);
        var text = new StringBuilder();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        // An explicit stack, never recursion: a page nests as deep as it likes.
        var stack = new Stack<(INode Node, bool Hidden, bool Code)>();
        stack.Push((document, false, false));
        var visited = 0;
        while (stack.Count > 0)
        {
            if (++visited % 4096 == 0) ct.ThrowIfCancellationRequested();
            var (node, isHidden, isCode) = stack.Pop();
            switch (node)
            {
                case IElement element:
                    var tag = element.LocalName;
                    if (Block.Contains(tag)) text.Append('\n');
                    isHidden = isHidden || Hides(element);
                    isCode = isCode || Code.Contains(tag);
                    if (!isHidden && tag == "a" && element.GetAttribute("href") is { Length: > 0 } href && links.Count < settings.MaxLinks
                        && Uri.TryCreate(page, href.Trim(), out var target)
                        && SourceAddress.Check(target.AbsoluteUri, settings.AllowedHosts).Url is { } link && seen.Add(link))
                        links.Add(link);
                    // What a template holds is not among its children.
                    if (element is IHtmlTemplateElement template) stack.Push((template.Content, true, isCode));
                    break;
                case IComment comment:
                    hidden.Append(comment.Data).Append('\n');
                    continue;
                case IText data when isHidden:
                    // Script and style are code, not prose: dropped, and not read by the screen.
                    if (!isCode && !string.IsNullOrWhiteSpace(data.Data)) hidden.Append(data.Data).Append('\n');
                    continue;
                case IText data:
                    text.Append(data.Data);
                    continue;
            }
            for (var i = node.ChildNodes.Length - 1; i >= 0; i--) stack.Push((node.ChildNodes[i], isHidden, isCode));
        }
        return text.ToString();
    }

    private static bool Hides(IElement element)
    {
        if (Dropped.Contains(element.LocalName) || element.HasAttribute("hidden")) return true;
        if (string.Equals(element.GetAttribute("aria-hidden")?.Trim(), "true", StringComparison.OrdinalIgnoreCase)) return true;
        if (element.GetAttribute("style") is not { Length: > 0 } raw) return false;
        var style = string.Concat(raw.Where(c => !char.IsWhiteSpace(c))).ToLowerInvariant();
        if (style.Contains("display:none", StringComparison.Ordinal) || style.Contains("visibility:hidden", StringComparison.Ordinal)) return true;
        // A font size of nothing, in any unit: 0, 0px, 0.0em. Not 0.9em.
        return FontSize().Matches(style).Any(m => m.Groups[1].Value.Any(char.IsAsciiDigit) && m.Groups[1].Value.All(c => c is '0' or '.' or ','));
    }
}
