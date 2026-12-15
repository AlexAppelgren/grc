using System;
using System.Collections.Generic;
using NpgsqlTypes;
using Pgvector;

namespace ComplianceWatch.Data.Entities;

public partial class SearchChunk
{
    public Guid Id { get; set; }

    public string SourceType { get; set; } = null!;

    public Guid SourceId { get; set; }

    public string Title { get; set; } = null!;

    public string Body { get; set; } = null!;

    public string HierarchyPath { get; set; } = null!;

    public DateOnly? ValidFrom { get; set; }

    public DateOnly? ValidTo { get; set; }

    public string Metadata { get; set; } = null!;

    public Vector? Embedding { get; set; }

    public string EmbeddingModel { get; set; } = null!;

    public string EmbeddingVersion { get; set; } = null!;

    public DateTime? EmbeddedAt { get; set; }

    public string Lang { get; set; } = null!;

    public NpgsqlTsVector? Tsv { get; set; }

    public bool Private { get; set; }

    public virtual Language LangNavigation { get; set; } = null!;
}
