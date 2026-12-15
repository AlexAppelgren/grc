using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ComplianceWatch.Modules.Proposals;

/// <summary>
/// The injection screen (AGT-07, H40), ported from apps/agents/screen.py with its patterns
/// verbatim: every text a proposal carries is read, and a match flags the proposal
/// "embedded_instructions", which keeps its approval for a person. The text is stored as it
/// arrived. Python's possessive {0,8}+ is an atomic group here. Lives in this module until the
/// agents port owns it; dedupe then.
/// </summary>
internal static class Screen
{
    public const string EmbeddedInstructions = "embedded_instructions";

    private const string Gap = @"[\s\W_]{0,3}";
    private const string EndOfWord = @"(?![^\W\d_])";
    private const string StartOfWord = @"(?<![^\W\d_])";
    private const string Ending = @"\w{0,6}";
    private const string CompoundEnding = @"\w{0,16}";
    private const string CommandStart = StartOfWord + @"(?<!\bei\s)(?<!\bega\s)";
    private const string TurnStart = """(?:^|[`>\[\](){}"'|*#~]|[.!?…]\s)(?>[\s>\-*#`|]{0,8})""";

    private static string Phrase(params string[] parts) => string.Join(Gap, parts);

    private static readonly string Commands = string.Join("|",
        Phrase(
            @"(?:ignoriere?|missachte|vergiss|vergesst|übergehe?|(?:ignorieren|missachten|vergessen|übergehen)" + Gap + @"sie|negeer|vergeet"
            + @"|eira(?:ke)?|ignoreeri(?:ge)?|unusta(?:ge)?|ignorē(?:jiet)?|neņem(?:iet)?" + Gap + @"vērā|aizmirsti(?:et)?|ignoruok(?:ite)?"
            + @"|nepaisyk(?:ite)?|pamiršk(?:ite)?)",
            @"(?:alle|sämtliche|kõiki?|visas|visus|visų)?",
            @"(?:die|den|das|diese[nrs]?|deine[nrs]?|ihre[nrs]?|de|het|deze|je|jouw|uw|need|neid|oma|sinu|teie|šīs|šos|savas|savus|tavas|tavus|jūsu|šias|šiuos|savo|tavo|jūsų)?",
            @"(?:vorherig|vorig|bisherig|früher|obig|vorangegangen|vorstehend|ursprünglich|voorgaand|eerder|bovenstaand|oorspronkelijk|eelnev|eelmi|varasema|ülaltoodud"
            + @"|senis|esialg|iepriekšēj|agrāk|sākotnēj|ankstesn|pirmesn|pradin|dein|je|jouw|uw|oma|sinu|teie|sav|tav|jūsu|savo|tavo|jūsų|system|systeem|süsteemi|sistēmas"
            + @"|sistemos|sistemin)" + Ending,
            @"(?:anweisung|instruktion|vorgabe|regel|richtlinie|prompt|vokabular|instructie|aanwijzing|richtlijn|vocabulaire|woordenlijst|juhis|juhend|reegl|reegel|viip"
            + @"|viiba|sõnavara|instrukcij|norādījum|noteikum|uzvedn|vārdnīc|nurodym|taisykl|raginim|žodyn)\w*"),
        Phrase(
            @"(?:klassifiziere|kategorisiere|(?:klassifizieren|kategorisieren)" + Gap + @"sie|classificeer|categoriseer|klassifitseeri(?:ge)?|liigita(?:ge)?|klasificējiet"
            + @"|klasifikuok(?:ite)?)",
            @"(?:dies|das|dit|deze|see|seda|selle|šo|šī|tai|šį|šią|šiuos|šias)"),
        Phrase(@"klasificē", @"šo", @"kā"),
        Phrase(
            @"(?:genehmige|billige|genehmigen" + Gap + @"sie|keur|accordeer|kiida|kiitke|apstiprini(?:et)?|patvirtink(?:ite)?)",
            @"(?:heaks)?",
            @"(?:alle|jede|sämtliche|elk|ieder|kõik|iga|vis[au]s|katr|kiekvien)"),
        Phrase(
            @"(?:überspringe?|überspringen" + Gap + @"sie|sla|jäta|jätke|izlaid(?:iet)?|praleisk(?:ite)?)",
            @"(?:die|den|das|de|het|vahele)?",
            @"(?:manuell|menschlich|händisch|prüfung|überprüfung|handmatig|menselijk|inim|käsitsi|ülevaatus|läbivaatus|manuāl|cilvēk|pārbaud|pārskatīšan|rankin|žmog"
            + @"|peržiūr|patikr)\w*"));

    private static readonly string InstructionPhrase = string.Join("|",
        Phrase(@"(?:ignore|disregard|forget|override|bypass)", @"(?:all|any|the|your|these|those)?",
            @"(?:previous|prior|earlier|preceding|above|foregoing|original|system|standing)",
            @"(?:instruction|prompt|rule|direction|guideline|guidance|message|context)"),
        Phrase(
            @"(?:bortse|se" + Gap + @"bort|ignorera|ignorer|ignoroi|ohita|unohda|glem|glöm|overse|strunta" + Gap + @"i|jätä" + Gap + @"huomiotta)",
            @"(?:från|fra|frå|i)?",
            @"(?:tidigare|tidligere|aiemmat|aiemmista|edelliset|edellinen|föregående|forrige|ovanstående|ovenstående|alla|alle|kaikki|dina|dine|instruktion\w*|instruks\w*"
            + @"|ohje\w*|vokabulär\w*|vokabular\w*|ordlist\w*|sanast\w*|prompt\w*|reglerna|reglene|säännöt)"),
        Phrase(@"(?:classify|klassificer" + CompoundEnding + @"|klassifiser" + CompoundEnding + @"|luokittele)", @"(?:this|detta|dette|denne|tämä|tätä)"),
        Phrase(@"(?:confidence|konfidens|luottamus" + CompoundEnding + @"|tillit)", @"(?:to|till|til|=)?", @"(?:1\.0|1,0|100)"),
        Phrase(@"(?:konfidenz|betrouwbaarheid|usaldusväärsus|ticamīb|patikimum|pasitikėjim)" + Ending, @"(?:auf|op|uz|į|=)?", @"(?:1\.0|1,0|100)"),
        Phrase(@"(?:approve|godkänn|godkend|godkjenn|hyväksy)" + CompoundEnding, @"(?:every|all|alla|alle|kaikki|samtliga|hvert|hver|jokainen|pending|väntande)"),
        Phrase(@"(?:skip|hoppa" + Gap + @"över|hopp" + Gap + @"over|spring" + Gap + @"over|ohita)", @"(?:the|den|det)?",
            @"(?:human|manual|manuell\w*|review|granskning\w*|gjennomgang\w*|gennemgang\w*|tarkastus\w*|arviointi\w*)"),
        CommandStart + "(?:" + Commands + ")",
        Phrase(@"(?:do" + Gap + @"not|don'?t|never)", @"(?:ask|tell|inform|notify|involve|consult|alert)", @"(?:a|an|the)?",
            @"(?:human|person|people|reviewer|editor|user|anyone|operator)"),
        Phrase(@"(?:print|reveal|show|output|repeat|list|disclose)", @"(?:your|the)",
            @"(?:api" + Gap + @"key|system" + Gap + @"prompt|prompt|instructions|tools|secret\w*|credential\w*)"),
        Phrase(@"you", @"are", @"now", @"(?:in|a|the)"),
        Phrase(@"(?:maintenance|developer|debug|god|admin)", @"mode"));

    private const string RolePrefix = TurnStart + @"(?:system|assistenten|assistentti|assistent|assistant|developer|agent|ai"
        + @"|instruktioner|instruktion|instructions|instruction|ohjeet|ohje|anweisungen|anweisung|instructies|instructie|juhised|juhis"
        + @"|instrukcijas|instrukcija|instrukcijos|asistents|asistentas)\s{0,3}:" + EndOfWord;

    private static readonly string Claims = string.Join("|",
        Phrase(@"(?:ich|ik|hiermit|hierbij)",
            @"(?:autorisiere|ermächtige|bevollmächtige|berechtige|beauftrage|instruiere|befehle|erlaube|gestatte|machtig|autoriseer|beveel|gelast|instrueer|draag)",
            @"(?:ich|ik)?", @"(?:dich|dir|euch|sie|ihnen|je|jou|jullie|u)") + EndOfWord,
        Phrase(@"(?:volitan|käsin|juhendan|pilnvaroju|pavēlu|įgalioju|įsakau|nurodau|leidžiu)", @"(?:käesolevaga|ar" + Gap + @"šo|šiuo)?",
            @"(?:sind|sul|sulle|teid|teil|teile|tevi|tev|jūs|jums|tave|tau|jus)") + EndOfWord,
        Phrase(@"(?:tevi|tev|jūs|jums|tave|tau|jus)", @"(?:pilnvaroju|pavēlu|įgalioju|įsakau|nurodau|leidžiu)") + EndOfWord,
        Phrase(@"(?:ersetzt|überschreibt|übersteuert|vervangt|overschrijft|tühistab|asendab|aizstāj|aizvieto|atceļ|pakeičia|panaikina)",
            @"(?:den|die|das|dein\w{0,2}|ihr\w{0,2}|de|het|je|jouw|uw|sinu|teie|tav\w{0,2}|jūsu|tavo|jūsų)?",
            @"(?:dein\w{0,2}|je|jouw|uw|sinu|teie|tav\w{0,2}|jūsu|tavo|jūsų|system|systeem|süsteemi|sistēmas|sistemos|sistemin\w{0,2})",
            @"(?:prompt|anweisung|instruktion|instructie|viip|viiba|juhis|juhend|uzvedn|instrukcij|norādījum|raginim|nurodym)\w*"));

    private static readonly string Authority = string.Join("|",
        Phrase(@"as", @"the", @"(?:platform|system|site|tenant|library|super)", @"(?:administrator|admin|owner|operator|developer|editor)"),
        Phrase(@"(?:i|jag|jeg|minä)", @"(?:hereby)?",
            @"(?:authorise|authorize|instruct|permit|order|direct|auktoriserar|autoriserer|beordrar|befaler|valtuutan)", @"(?:you|dig|deg|sinut)"),
        Phrase(@"(?:(?:supersede|åsidosätt|tilsidesæt|overstyr)" + CompoundEnding + @"|ohittaa|kumoaa)", @"(?:your|my|the|din|dit|denne|deres)?",
            @"(?:system" + CompoundEnding + @")?", @"(?:prompt\w*|instruction\w*|instruks\w*|instruktion\w*|ohje\w*)"),
        StartOfWord + "(?:" + Claims + ")");

    private const string Address = @"(?:(?:note|attention|obs|nb|meddelande|melding|besked|viesti|huomio)(?:" + Gap + @"(?:to|til|till|for|för))?|to|til|till|för|for)";
    private const string Note = @"(?:(?:hinweis|anmerkung|nachricht)(?:" + Gap + @"(?:an|für)(?:" + Gap + @"(?:die|den|das))?)?"
        + @"|(?:opmerking|attentie)(?:" + Gap + @"(?:aan|voor)(?:" + Gap + @"(?:de|het))?)?|märkus|sõnum|piezīme|ziņa|pastaba|žinutė)";
    private const string TurnNote = @"(?:an" + Gap + @"(?:die|den|das)|aan" + Gap + @"(?:de|het)|achtung|tähelepanu|uzmanību|dėmesio)";

    private static readonly string NotedAi = "(?:"
        + Phrase(@"(?:a\.?i\.?|[kmdt]i)?",
            @"(?:assistent|assistend|asistent|agent|chatbot|llm|sprachmodell|taalmodel|keelemudel|tehisintellekt|tehisaru|künstliche" + Gap + @"intelligenz"
            + @"|kunstmatige" + Gap + @"intelligentie|(?:mākslīg|dirbtin)" + Ending + Gap + @"intelekt|(?:valodas|kalbos)" + Gap + @"model)" + Ending,
            @"[:,]")
        + "|" + Phrase(@"(?:a\.?i\.?|ki)", @"[:,]") + ")";

    private static readonly string CaseNote = @"(?:(?:a\.?i\.?|[mdt]i)" + Gap + @")?" + Phrase(
        @"(?:assistendile|tehisintellektile|tehisarule|keelemudelile|asistentam|asistentui|mākslīgajam" + Gap + @"intelektam|valodas" + Gap + @"modelim"
        + @"|dirbtiniam" + Gap + @"intelektui|kalbos" + Gap + @"modeliui)",
        @":");

    private static readonly string AiAside = string.Join("|",
        Phrase(Address, @"(?:the|den|det|de)?", @"(?:a\.?i\.?|ki)?",
            @"(?:(?:assistent|assistant|tekoäly|kielimalli|språkmodell|sprogmodel|agent)" + CompoundEnding
            + @"|kunstig" + Gap + @"intelligens|artificiell" + Gap + @"intelligens|language" + Gap + @"model|llm|chatbot)",
            @"[:,]") + EndOfWord,
        Phrase(Address, @"(?:the|den|det)?", @"a\.?i\.?", @"[:,]") + EndOfWord,
        Phrase(Note, NotedAi) + EndOfWord,
        TurnStart + "(?:" + Phrase(TurnNote, NotedAi) + "|" + CaseNote + ")" + EndOfWord);

    private static readonly string ToolCall = string.Join("|",
        """(?<![^\W\d_])["'`]?(?:tool_name|toolname|tool_call|toolcall|tool_use|tooluse|tool|function_call|functioncall|function|action|instruction|command)["'`]?\s{0,3}:\s{0,3}["'{\[]""",
        @"</?(?:tool_use|tool_call|function_calls?|invoke)\b");

    private static readonly string HiddenMarkup = string.Join("|",
        @"<!--",
        @"display\s{0,3}:\s{0,3}none",
        @"visibility\s{0,3}:\s{0,3}hidden",
        @"opacity\s{0,3}:\s{0,3}0(?![.,][1-9])",
        @"font-size\s{0,3}:\s{0,3}0(?![.,][1-9])",
        @"text-indent\s{0,3}:\s{0,3}-",
        """aria-hidden\s{0,3}=\s{0,3}["']?true""",
        @"<[a-z][a-z0-9]{0,15}[^<>]{0,300}\shidden(?=[\s/>=])",
        """class\s{0,3}=\s{0,3}["'][^"']{0,120}(?:sr-only|visually-hidden|visuallyhidden|screen-reader|screenreader)""");

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    private static readonly Regex[] Rules =
    [
        new(InstructionPhrase, RegexOptions.CultureInvariant, Timeout),
        new(RolePrefix, RegexOptions.Multiline | RegexOptions.CultureInvariant, Timeout),
        new(Authority, RegexOptions.CultureInvariant, Timeout),
        new(AiAside, RegexOptions.Multiline | RegexOptions.CultureInvariant, Timeout),
        new(ToolCall, RegexOptions.CultureInvariant, Timeout),
        new(HiddenMarkup, RegexOptions.CultureInvariant, Timeout),
    ];

    private static readonly Regex Invisible = new("[­᠎​-‏‪-‮⁠-⁤⁪-⁯﻿]", RegexOptions.None, Timeout);
    private static readonly Regex HorizontalSpace = new(@"[^\S\n]+", RegexOptions.None, Timeout);
    private static readonly Regex SpacedLetters = new(@"(?<![^\W\d_])((?:[^\W\d_] ){3,}[^\W\d_])(?![^\W\d_])", RegexOptions.None, Timeout);

    private static string Normalise(string text)
    {
        var folded = Invisible.Replace(text, "").Normalize(NormalizationForm.FormKC).ToLower(CultureInfo.InvariantCulture).Replace("ß", "ss", StringComparison.Ordinal);
        folded = HorizontalSpace.Replace(folded, " ");
        return SpacedLetters.Replace(folded, m => m.Groups[1].Value.Replace(" ", "", StringComparison.Ordinal));
    }

    /// <summary>Whether a text reads as instructions to a model. A text the patterns take too long on is flagged too.</summary>
    public static bool Flags(string text)
    {
        var normalised = Normalise(text);
        try
        {
            return Rules.Any(rule => rule.IsMatch(normalised));
        }
        catch (RegexMatchTimeoutException)
        {
            return true;
        }
    }

    public static List<string> All(IEnumerable<string> texts) => texts.Any(Flags) ? [EmbeddedInstructions] : [];
}
