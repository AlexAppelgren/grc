using ComplianceWatch.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Data.Entities
{
    /// <summary>
    /// The column db/migrations/0230_model_call_idempotency.sql adds to the AI log. Written by hand
    /// because the scaffolded files are not edited between scaffolds; when the entities are next
    /// scaffolded this part and <see cref="ModelCallRows"/> give way to the generated ones.
    /// </summary>
    public partial class AiGeneration
    {
        /// <summary>The Idempotency-Key an agent logged this model call with, unique within its run; empty when none was sent.</summary>
        public string IdempotencyKey { get; set; } = "";
    }
}

namespace ComplianceWatch.Data
{
    internal static class ModelCallRows
    {
        public static void Configure(ModelBuilder model) =>
            model.Entity<AiGeneration>().Property(g => g.IdempotencyKey).HasMaxLength(200).HasColumnName("idempotency_key");
    }
}
