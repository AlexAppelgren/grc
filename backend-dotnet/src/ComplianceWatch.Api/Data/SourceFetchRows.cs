using ComplianceWatch.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Data.Entities
{
    /// <summary>
    /// One request to the source gateway (db/migrations/0160_source_fetch.sql, ADR 0077). Written by
    /// hand because the scaffolded files are not edited between scaffolds; when the entities are next
    /// scaffolded this class and <see cref="SourceFetchRows"/> give way to the generated ones.
    /// </summary>
    public class SourceFetch
    {
        public Guid Id { get; set; }
        public Guid AgentRunId { get; set; }
        public Guid MachinePrincipalId { get; set; }
        public string Url { get; set; } = null!;
        public string? FinalUrl { get; set; }
        public string Status { get; set; } = null!;
        public string ReasonCode { get; set; } = "";
        public int? HttpStatus { get; set; }
        public string ContentType { get; set; } = "";
        public string Sha256 { get; set; } = "";
        public string Text { get; set; } = "";
        /// <summary>Schema SourceFetchLinks: a JSON array of strings, each an https address on the allowlist.</summary>
        public string Links { get; set; } = "[]";
        public List<string> RiskFlags { get; set; } = [];
        public bool Truncated { get; set; }
        public Guid? ServedFromId { get; set; }
        public string IdempotencyKey { get; set; } = "";
        public DateTime RequestedAt { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? FinishedAt { get; set; }
    }
}

namespace ComplianceWatch.Data
{
    public partial class AppDb
    {
        public DbSet<SourceFetch> SourceFetches => Set<SourceFetch>();
    }

    internal static class SourceFetchRows
    {
        public static void Configure(ModelBuilder model) => model.Entity<SourceFetch>(e =>
        {
            e.ToTable("source_fetch");
            e.HasKey(f => f.Id);
            e.Property(f => f.Id).ValueGeneratedNever().HasColumnName("id");
            e.Property(f => f.AgentRunId).HasColumnName("agent_run_id");
            e.Property(f => f.MachinePrincipalId).HasColumnName("machine_principal_id");
            e.Property(f => f.Url).HasMaxLength(2000).HasColumnName("url");
            e.Property(f => f.FinalUrl).HasMaxLength(2000).HasColumnName("final_url");
            e.Property(f => f.Status).HasMaxLength(16).HasColumnName("status");
            e.Property(f => f.ReasonCode).HasMaxLength(64).HasColumnName("reason_code");
            e.Property(f => f.HttpStatus).HasColumnName("http_status");
            e.Property(f => f.ContentType).HasMaxLength(200).HasColumnName("content_type");
            e.Property(f => f.Sha256).HasMaxLength(64).HasColumnName("sha256");
            e.Property(f => f.Text).HasColumnName("text");
            e.Property(f => f.Links).HasColumnType("jsonb").HasColumnName("links");
            e.Property(f => f.RiskFlags).HasColumnType("character varying(40)[]").HasColumnName("risk_flags");
            e.Property(f => f.Truncated).HasColumnName("truncated");
            e.Property(f => f.ServedFromId).HasColumnName("served_from_id");
            e.Property(f => f.IdempotencyKey).HasMaxLength(64).HasColumnName("idempotency_key");
            e.Property(f => f.RequestedAt).HasColumnName("requested_at");
            e.Property(f => f.StartedAt).HasColumnName("started_at");
            e.Property(f => f.FinishedAt).HasColumnName("finished_at");
        });
    }
}
