using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class VocabularySuggestion
{
    public Guid Id { get; set; }

    public string ListName { get; set; } = null!;

    public string Key { get; set; } = null!;

    public string Labels { get; set; } = null!;

    public string UsageNote { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? ResolvedAt { get; set; }

    public string Status { get; set; } = null!;

    public Guid SuggestedById { get; set; }

    public virtual AppUser SuggestedBy { get; set; } = null!;
}
