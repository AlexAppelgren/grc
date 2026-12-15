using ComplianceWatch.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Data;

/// <summary>
/// Corrects five relationships the scaffold read as one-to-one. A record has one translation row
/// per language (a foreign key in Django); the partial unique index `*_one_original` allows one
/// original among them, which the scaffold took for one row in all. Read as one-to-one, adding a
/// second language's row severs the first and the save fails, so a record written in a language
/// other than English plus its English translation could not be approved.
/// </summary>
internal static class TranslationRows
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<Instrument>().Ignore(i => i.InstrumentTitle).Ignore(i => i.InstrumentSummary);
        model.Entity<Obligation>().Ignore(o => o.ObligationTitle);
        model.Entity<ObligationVersion>().Ignore(v => v.ObligationSummary);
        model.Entity<ProvisionVersion>().Ignore(v => v.ProvisionText);
        model.Entity<InstrumentTitle>().HasOne(t => t.Instrument).WithMany().HasForeignKey(t => t.InstrumentId)
            .OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("instrument_title_instrument_id_25c565af_fk_instrument_id");
        model.Entity<InstrumentSummary>().HasOne(s => s.Instrument).WithMany().HasForeignKey(s => s.InstrumentId)
            .OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("instrument_summary_instrument_id_a034530f_fk_instrument_id");
        model.Entity<ObligationTitle>().HasOne(t => t.Obligation).WithMany().HasForeignKey(t => t.ObligationId)
            .OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("obligation_title_obligation_id_b2f929b6_fk_obligation_id");
        model.Entity<ObligationSummary>().HasOne(s => s.Version).WithMany().HasForeignKey(s => s.VersionId)
            .OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("obligation_summary_version_id_ba410b1b_fk_obligation_version_id");
        model.Entity<ProvisionText>().HasOne(t => t.Version).WithMany().HasForeignKey(t => t.VersionId)
            .OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("provision_text_version_id_dcbd7d99_fk_provision_version_id");
    }
}
