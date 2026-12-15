namespace ComplianceWatch.Modules.Taxonomy;

/// <summary>
/// The public registers' own wording mapped to term keys, per authority (FP-05,
/// PUBLIC_REGISTERS.md 4.1): `categories` maps a business name, `licences` a licence line by a
/// phrase it `contains` or a code it `equals`. Copied verbatim from the Django edition's
/// apps/tenants/register_terms.json; edit both together.
/// </summary>
internal static class RegisterTermsJson
{
    public const string Text = """"
{
  "about": "Turns a supervisor's own wording in its public register into scope term keys (dimension:key), per authority key. PUBLIC_REGISTERS.md section 4.1, D-121. 'categories' maps a business name exactly as the register writes it, main or other business; the terms are what the licence allows, not what the company chooses to do: a Swedish credit institution (a bank or a credit market company) may provide payment services and means of payment and safekeep securities (lag (2004:297) om bank- och finansieringsrörelse 7 kap. 1 § 4, 5 and 9), so it is never excluded from payments, card issuing and acquiring or custody; an empty list marks a name as known and mapped to nothing. 'licences' maps a phrase found in a licence's text, compared case-insensitively; a licence matching no phrase is shown and not mapped. Every key must already be a term of the live taxonomy; one that is not is dropped. Wording read from Finansinspektionen's CSV export on 2026-10-05 (Verification_Log.md). 'licences' rules with 'equals' instead of 'contains' match a bare licence code only when it is the whole line (so IRK never matches IRKA). Every business name and licence line in FI's full register export of 2026-11-09 is mapped or marked known-and-unmapped from FI's own sources: its category list, its licence list and its code list 'Verksamheter och tillstånd i Företagsregistret' (2018-04-23); codes no FI source defines are left out and listed in docs/TODO_FOR_alex.md.",
  "fi": {
    "categories": {
      "Bankaktiebolag": [
        "legal_entity:bank",
        "regime:banking",
        "regime:payments",
        "service_type:custody",
        "licensed_activity:card_issuing",
        "licensed_activity:card_acquiring"
      ],
      "Sparbank": [
        "legal_entity:bank",
        "regime:banking",
        "regime:payments",
        "service_type:custody",
        "licensed_activity:card_issuing",
        "licensed_activity:card_acquiring"
      ],
      "Medlemsbank": [
        "legal_entity:bank",
        "regime:banking",
        "regime:payments",
        "service_type:custody",
        "licensed_activity:card_issuing",
        "licensed_activity:card_acquiring"
      ],
      "Kreditmarknadsbolag": [
        "legal_entity:credit_market_company",
        "regime:banking",
        "regime:payments",
        "service_type:custody",
        "licensed_activity:card_issuing",
        "licensed_activity:card_acquiring"
      ],
      "Kreditmarknadsförening": [
        "legal_entity:credit_market_company",
        "regime:banking",
        "regime:payments",
        "service_type:custody",
        "licensed_activity:card_issuing",
        "licensed_activity:card_acquiring"
      ],
      "Bostadskreditinstitut": [
        "regime:banking"
      ],
      "Konsumentkreditinstitut": [
        "regime:banking"
      ],
      "Värdepappersbolag": [
        "legal_entity:investment_firm",
        "regime:securities"
      ],
      "Fondbolag": [
        "legal_entity:fund_company",
        "regime:securities"
      ],
      "Auktoriserad AIF-förvaltare": [
        "legal_entity:fund_company",
        "regime:securities"
      ],
      "Registrerad AIF-förvaltare": [
        "legal_entity:fund_company",
        "regime:securities"
      ],
      "Riksbolag, livförsäkringar": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Riksbolag, skadeförsäkringar": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Riksbolag, unit-linked": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Riksbolag, skadecaptive": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Försäkringsförening": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Tjänstepensionsaktiebolag": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Tjänstepensionsförening": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Ömsesidigt tjänstepensionsbolag": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Betalningsinstitut": [
        "legal_entity:payment_institution",
        "regime:payments"
      ],
      "Registrerad betaltjänstleverantör": [
        "legal_entity:payment_institution",
        "regime:payments"
      ],
      "Svenskt e-pengainstitut": [
        "legal_entity:emoney_institution",
        "regime:payments"
      ],
      "Försäkringsdistribution": [
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Stort Institut": [],
      "Medelstort institut": [],
      "Litet och icke-komplext institut": [],
      "Annan verksamhet": [],
      "Utländsk delfond (UCITS)": [],
      "Utländsk AIF-fond": [],
      "Utländsk AIF-förvaltare": [
        "legal_entity:fund_company",
        "regime:securities"
      ],
      "Delfond av utländsk AIF": [],
      "Utländskt fondföretag inom EES, 1:7": [],
      "Utl.värdepappersbolag i EES, gräns.handel": [
        "legal_entity:investment_firm",
        "regime:securities"
      ],
      "Utl. Förs.bolag, gränsöverskridande handel, skade": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Värdepappersfond": [],
      "Små pensionsstiftelser": [],
      "Svensk AIF-fond (inte SPECFO)": [],
      "Utländsk bank, gränsöverskridande handel": [
        "legal_entity:bank",
        "regime:banking"
      ],
      "Utländskt betalningsinstitut": [
        "legal_entity:payment_institution",
        "regime:payments"
      ],
      "Finansiella institut": [],
      "Utländskt e-pengainstitut, gränsöverskridande hand": [
        "legal_entity:emoney_institution",
        "regime:payments"
      ],
      "Utländskt betalningsinstitut, svenskt ombud": [
        "regime:payments"
      ],
      "Specialfond": [],
      "Utländsk leverantör av kryptotillgångstjänster": [],
      "Utländskt försäkringsbolag, gränsöverskridande han": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Registrerad AIF-förvaltare (Intern)": [
        "legal_entity:fund_company",
        "regime:securities"
      ],
      "Utländskt förvaltningsbolag inom EES, 1:6": [
        "legal_entity:fund_company",
        "regime:securities"
      ],
      "Inkassoföretag": [],
      "Utländskt managementbolag (utan tillstånd)": [
        "regime:securities"
      ],
      "Utländskt betalningsinstitut, gränsöverskridande h": [
        "legal_entity:payment_institution",
        "regime:payments"
      ],
      "Svenskt bankaktiebolag, utländsk filial": [
        "legal_entity:bank",
        "regime:banking",
        "regime:payments",
        "service_type:custody",
        "licensed_activity:card_issuing",
        "licensed_activity:card_acquiring"
      ],
      "Utl.kreditmarknadsbolag, gränsöverskridande handel": [
        "legal_entity:credit_market_company",
        "regime:banking"
      ],
      "Stora pensionsstiftelser": [],
      "Ombud för betalningsinstitut/registrerad betaltjän": [
        "regime:payments"
      ],
      "Utländsk AIF-förvaltare, svensk filial": [
        "legal_entity:fund_company",
        "regime:securities"
      ],
      "Utländsk bank, svensk filial": [
        "legal_entity:bank",
        "regime:banking"
      ],
      "Större lokala försäkringsbolag": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Svenskt försäkringsbolag, utländsk filial, skad": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Utländskt bostadskreditinstitut, gränsöverskridand": [
        "regime:banking"
      ],
      "Utländskt försäkringsbolag, svensk filial, skade": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Kreatursförsäkringar": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Utl lev. av gräsrotsfinansieringstjänst, gräns in": [
        "regime:securities"
      ],
      "Svenskt kreditmarknadsbolag, utländsk filial": [
        "legal_entity:credit_market_company",
        "regime:banking",
        "regime:payments",
        "service_type:custody",
        "licensed_activity:card_issuing",
        "licensed_activity:card_acquiring"
      ],
      "Betalningsinstrument inom ett begränsat nätverk": [],
      "Utländskt förvaltningsbolag, svensk filial": [
        "legal_entity:fund_company",
        "regime:securities"
      ],
      "Sv. Ank. ombud till utl.värdepappersbolag i EES": [
        "regime:securities"
      ],
      "Inlåningsföretag": [
        "regime:banking"
      ],
      "Utländskt vp-bolag i EES, svensk filial": [
        "legal_entity:investment_firm",
        "regime:securities"
      ],
      "Mellanstora pensionsstiftelser": [],
      "Kreditförvaltare": [
        "regime:banking"
      ],
      "EES Vp-bolag verksamt i SE genom ank. omb./filial": [
        "legal_entity:investment_firm",
        "regime:securities"
      ],
      "Mindre försäkringsförening med undantag": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Utländskt ombud till svenskt betalningsinstitut": [
        "regime:payments"
      ],
      "Utländsk AIF-fond (utan tillstånd)": [],
      "Understödsförening, begränsad tillsyn": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Mindre lokalt försäkringsbolag": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Omb. sv. Bet./e-penginstitut/reg. e-pengautgivare": [
        "regime:payments"
      ],
      "Utländsk AIF-förvaltare (Intern)": [
        "legal_entity:fund_company",
        "regime:securities"
      ],
      "Betalningsinstitut, utländsk filial": [
        "legal_entity:payment_institution",
        "regime:payments"
      ],
      "Svenskt vp-bolag, utländsk filial inom EES": [
        "legal_entity:investment_firm",
        "regime:securities"
      ],
      "Svenskt försäkringsbolag, utländsk filial, liv": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Utländskt betalningsinstitut, svensk filial": [
        "legal_entity:payment_institution",
        "regime:payments"
      ],
      "Utl. värdepapperscentral i EES, gräns.tjänster": [
        "regime:securities"
      ],
      "Auktoriserad AIF-förvaltare (Intern)": [
        "legal_entity:fund_company",
        "regime:securities"
      ],
      "Understödsförening": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Leverantör av gräsrotsfinansieringstjänster": [
        "regime:securities"
      ],
      "Utländskt e-pengainstituts svenska ombud": [
        "regime:payments"
      ],
      "Utl. anknutet ombud till svenskt värdepappersbolag": [
        "regime:securities"
      ],
      "Utländsk Kreditförvaltare, Gränsöverskridande Hand": [
        "regime:banking"
      ],
      "Svenskt e-pengainstitut, utländsk filial": [
        "legal_entity:emoney_institution",
        "regime:payments"
      ],
      "Svensk AIF-förvaltare, utländsk filial": [
        "legal_entity:fund_company",
        "regime:securities"
      ],
      "Försäkringsförening med undantag": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Betydande filialer till kreditinstitut inom EU/EES": [
        "legal_entity:bank",
        "regime:banking"
      ],
      "Utländskt tjänstepensionsinstitut": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Utländskt försäkringsbolag, svensk filial, liv": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Bet.trans. via elektr. kommunikations nätverk": [],
      "MTF/Handelsplattform": [
        "regime:securities"
      ],
      "Administratör av referensvärden": [
        "regime:securities"
      ],
      "Utländskt ombud till svenskt e-pengainstitut": [
        "regime:payments"
      ],
      "Svenskt fondbolag, utländsk filial": [
        "legal_entity:fund_company",
        "regime:securities"
      ],
      "Utländskt försäkringsbolag, svensk agentur, skade": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Röstningsrådgivare": [],
      "Syntetisk värdepappersfond": [],
      "Börs": [
        "regime:securities"
      ],
      "Clearingorganisation": [
        "regime:securities"
      ],
      "AP fond": [],
      "Utländskt kreditmarknadsbolag, svensk filial": [
        "legal_entity:credit_market_company",
        "regime:banking"
      ],
      "Reglerad marknad": [
        "regime:securities"
      ],
      "Utländskt försäkringsbolag, svensk agentur, liv": [
        "legal_entity:insurer",
        "regime:insurance",
        "service_type:insurance_distribution"
      ],
      "Utl. Vp-bolag (ej EES) med filial i Sverige": [
        "legal_entity:investment_firm",
        "regime:securities"
      ],
      "Leverantör av kryptotillgångstjänster": [],
      "Värdepapperscentral": [
        "regime:securities"
      ],
      "Utländskt vp-bolag utanför EES, svensk filial": [
        "legal_entity:investment_firm",
        "regime:securities"
      ],
      "Central motpart": [
        "regime:securities"
      ],
      "Skeppshypotek": [
        "regime:banking"
      ]
    },
    "licences": [
      {
        "contains": "bankrörelse",
        "terms": [
          "regime:banking",
          "regime:payments",
          "service_type:custody",
          "licensed_activity:card_issuing",
          "licensed_activity:card_acquiring"
        ]
      },
      {
        "contains": "finansieringsrörelse",
        "terms": [
          "regime:banking",
          "regime:payments",
          "service_type:custody",
          "licensed_activity:card_issuing",
          "licensed_activity:card_acquiring"
        ]
      },
      {
        "contains": "mottagande av insättningar",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "contains": "utlåning, omfattande",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "contains": "säkerställda obligationer",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "contains": "konsumentkreditgivning",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "contains": "bostadskreditgivning",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "contains": "ge ut betalningsinstrument",
        "terms": [
          "regime:payments",
          "licensed_activity:card_issuing",
          "licensed_activity:card_acquiring"
        ]
      },
      {
        "contains": "betaltjänster",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "genomföra betalningstransaktioner",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "penningöverföring",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "betalningsinitieringstjänster",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "kontoinformationstjänster",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "tjänster kontantuttag",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "tjänster kontantinsättning",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "elektroniska pengar",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "investeringsrådgivning",
        "terms": [
          "service_type:advice",
          "regime:securities"
        ]
      },
      {
        "contains": "lämna investeringsråd",
        "terms": [
          "service_type:advice",
          "regime:securities"
        ]
      },
      {
        "contains": "portföljförvaltning",
        "terms": [
          "service_type:portfolio_management",
          "regime:securities"
        ]
      },
      {
        "contains": "förvara finansiella instrument",
        "terms": [
          "service_type:custody",
          "regime:securities"
        ]
      },
      {
        "contains": "förvaring och förvaltning av värdepapper",
        "terms": [
          "service_type:custody",
          "regime:securities"
        ]
      },
      {
        "contains": "förvaring av finansiellt instrument",
        "terms": [
          "service_type:custody",
          "regime:securities"
        ]
      },
      {
        "contains": "vidarebefordran av order",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "vidarebefordra order",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "utförande av order",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "för egen räkning",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "placering av finansiella instrument",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "garantigivning",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "garantiverksamhet",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "finansiella analyser",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "valutatjänster i samband med investeringstjänster",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "transaktion med finansiellt instrument",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "investeringstjänster",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "handelsplattform",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "fondverksamhet",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "alternativa investeringsfonder",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "förvaltare av fondandelar",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "försäkringsdistribution",
        "terms": [
          "regime:insurance",
          "service_type:insurance_distribution"
        ]
      },
      {
        "contains": "(direkt)",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "(indirekt)",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "koncession",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "tjänstepensionsföretag",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "fondföretag hemmahörande inom ees",
        "terms": []
      },
      {
        "contains": "godkända fondbestämmelser",
        "terms": []
      },
      {
        "contains": "euveca",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "finansanalys",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "kredit till investerare",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "borgensförbindelser",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "contains": "fusioner och uppköp",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "värdepappersemissioner",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "equals": "FÖFÖ",
        "terms": [
          "regime:insurance",
          "service_type:insurance_distribution"
        ]
      },
      {
        "contains": "diverse instrument",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "betalningsmedel",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "kapitalstruktur",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "lagen (1996:1006)",
        "terms": []
      },
      {
        "contains": "finansiell leasing",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "contains": "penningmarknadsmäkling",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "kreditupplysningstjänster",
        "terms": []
      },
      {
        "contains": "överlåtbara värdepapper",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "lag (2004:46) om värdepappersfonder 2 kap. 1",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "ränteinstrument",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "utländsk valuta.",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "contains": "bankfacktjänster",
        "terms": []
      },
      {
        "contains": "penningmarknadsinstrument",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "terminer och optioner",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "euveca",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "kryptotillgång",
        "terms": []
      },
      {
        "contains": "kryptotillgång",
        "terms": []
      },
      {
        "contains": "kryptotillgång",
        "terms": []
      },
      {
        "contains": "placera fondmedel",
        "terms": []
      },
      {
        "contains": "indrivning av fordringar",
        "terms": []
      },
      {
        "contains": "kryptotillgång",
        "terms": []
      },
      {
        "contains": "förvaltningsbolag",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "kryptotillgång",
        "terms": []
      },
      {
        "contains": "förvaltningsbolag",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "förvärvande av betalningsinstrument",
        "terms": [
          "regime:payments",
          "licensed_activity:card_issuing",
          "licensed_activity:card_acquiring"
        ]
      },
      {
        "contains": "betaltransaktioner",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "eltif",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "capital redemption",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "försäkringsförmedling",
        "terms": [
          "regime:insurance",
          "service_type:insurance_distribution"
        ]
      },
      {
        "terms": [],
        "equals": "BEMB"
      },
      {
        "contains": "motorfordonsansvar",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "lämna och förmedla kredit",
        "terms": []
      },
      {
        "contains": "kryptotillgång",
        "terms": []
      },
      {
        "contains": "eltif",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "medverka vid finansiering",
        "terms": []
      },
      {
        "contains": "motorfordonsansvar",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "förvaltningsbolag",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "annan sidoverksamhet",
        "terms": []
      },
      {
        "terms": [],
        "equals": "OPRS"
      },
      {
        "contains": "betaltransaktioner",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "förvaltning av pensionsfonder",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "equals": "IRK",
        "terms": []
      },
      {
        "contains": "kryptotillgång",
        "terms": []
      },
      {
        "contains": "kryptotillgång",
        "terms": []
      },
      {
        "contains": "inlåningsverksamhet",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "contains": "företagsförvärv",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "sonderande marknadsföring",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "kryptotillgång",
        "terms": []
      },
      {
        "contains": "medel från låntagare",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "contains": "betalningstransaktion via",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "kryptotillgång",
        "terms": []
      },
      {
        "contains": "lämna ekonomisk rådgivning",
        "terms": []
      },
      {
        "contains": "otf-plattform",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "understödsförening",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "administration av fondandelar",
        "terms": [
          "service_type:custody",
          "regime:securities"
        ]
      },
      {
        "contains": "notarietjänst",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "värdepapperskonton på högsta nivå",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "gräsrotsfinansieringstjänster",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "driva valutahandel",
        "terms": []
      },
      {
        "contains": "sonderande marknadsföring",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "medel med redovisningsskyldighet",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "understödsförening",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "ikläda sig garantiförbindelser",
        "terms": []
      },
      {
        "contains": "konsumentkreditförmedling",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "contains": "bostadskreditförmedling",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "contains": "kunders medel på konto",
        "terms": []
      },
      {
        "terms": [],
        "equals": "BEMC"
      },
      {
        "contains": "publiceringsenhet",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "förvaltningsbolag",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "terms": [],
        "equals": "BEMA"
      },
      {
        "terms": [],
        "equals": "F571"
      },
      {
        "contains": "tontiner",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "terms": [],
        "equals": "OPRA"
      },
      {
        "terms": [],
        "equals": "IRKA"
      },
      {
        "contains": "eltif",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "eltif",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "lag (2004:46) om värdepappersfonder 2 kap. 1",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "understödsförening",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "lag (2004:46) om värdepappersfonder 2 kap. 1",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "värdepappersemissioner",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "förvara värdepapper",
        "terms": []
      },
      {
        "contains": "virtuell valuta",
        "terms": []
      },
      {
        "contains": "verksamhetsformer som avses i artikel",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "mtf-plattform",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "lagen (1996:1006)",
        "terms": []
      },
      {
        "terms": [],
        "equals": "MVAR"
      },
      {
        "contains": "intern metod för att mäta motpartsrisk",
        "terms": []
      },
      {
        "contains": "fondandelar för förvaring",
        "terms": [
          "service_type:custody",
          "regime:securities"
        ]
      },
      {
        "contains": "otf-plattform",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "medel från låntagare",
        "terms": [
          "regime:banking"
        ]
      },
      {
        "equals": "FOND",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "terms": [
          "service_type:advice",
          "regime:securities"
        ],
        "equals": "INVR"
      },
      {
        "terms": [
          "service_type:advice",
          "regime:securities"
        ],
        "equals": "INFÖ"
      },
      {
        "contains": "avveckling av betalningar",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "avveckling av betalningar",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "mtf-plattform",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "reglerad marknad",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "terms": [
          "service_type:portfolio_management",
          "regime:securities"
        ],
        "equals": "VP4"
      },
      {
        "contains": "eltif",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "eltif",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "understödsförening",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "understödsförening",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "equals": "SKAD",
        "terms": [
          "regime:insurance",
          "service_type:insurance_distribution"
        ]
      },
      {
        "contains": "gräsrotsfinansieringstjänster",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "terms": [],
        "equals": "IAFI"
      },
      {
        "contains": "betalningsmedel",
        "terms": [
          "regime:payments"
        ]
      },
      {
        "contains": "referensvärden",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "terms": [],
        "equals": "SJUB"
      },
      {
        "contains": "verksamhetsformer som avses i artikel",
        "terms": [
          "regime:insurance"
        ]
      },
      {
        "contains": "likviditetskravet",
        "terms": []
      },
      {
        "contains": "csdr",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "csdr",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "csdr",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "csdr",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "csdr",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "csdr",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "csdr",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "csdr",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "avvecklingssystem för värdepapper",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "värdepapperskonton på högsta nivå",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "notarietjänst",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "central motpart",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "börs att driva sidoverksamhet",
        "terms": [
          "regime:securities"
        ]
      },
      {
        "contains": "apa-leverantör",
        "terms": [
          "regime:securities"
        ]
      }
    ]
  }
}
"""";
}
