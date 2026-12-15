using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Language
{
    public Guid Id { get; set; }

    public string Key { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string TextSearchConfig { get; set; } = null!;

    public bool Active { get; set; }

    public DateTime Created { get; set; }

    public virtual ICollection<AppUser> AppUsers { get; set; } = new List<AppUser>();

    public virtual ICollection<ContentLanguage> ContentLanguages { get; set; } = new List<ContentLanguage>();

    public virtual ICollection<EvalQuestion> EvalQuestions { get; set; } = new List<EvalQuestion>();

    public virtual ICollection<InstrumentSummary> InstrumentSummaries { get; set; } = new List<InstrumentSummary>();

    public virtual ICollection<InstrumentTitle> InstrumentTitles { get; set; } = new List<InstrumentTitle>();

    public virtual ICollection<Jurisdiction> Jurisdictions { get; set; } = new List<Jurisdiction>();

    public virtual ICollection<ObligationSummary> ObligationSummaries { get; set; } = new List<ObligationSummary>();

    public virtual ICollection<ObligationTitle> ObligationTitles { get; set; } = new List<ObligationTitle>();

    public virtual ICollection<Organisation> Organisations { get; set; } = new List<Organisation>();

    public virtual ICollection<ProblemReport> ProblemReports { get; set; } = new List<ProblemReport>();

    public virtual ICollection<ProvisionText> ProvisionTexts { get; set; } = new List<ProvisionText>();

    public virtual ICollection<SearchChunk> SearchChunks { get; set; } = new List<SearchChunk>();
}
