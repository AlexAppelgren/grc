using System;
using System.Collections.Generic;
using ComplianceWatch.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Data;

public partial class AppDb : DbContext
{
    public AppDb(DbContextOptions<AppDb> options)
        : base(options)
    {
    }

    public virtual DbSet<CaseAction> CaseActions { get; set; }

    public virtual DbSet<Agent> Agents { get; set; }

    public virtual DbSet<AgentAccess> AgentAccesses { get; set; }

    public virtual DbSet<AgentAccessCall> AgentAccessCalls { get; set; }

    public virtual DbSet<AgentAccessDepartment> AgentAccessDepartments { get; set; }

    public virtual DbSet<AgentAccessProduct> AgentAccessProducts { get; set; }

    public virtual DbSet<AgentRun> AgentRuns { get; set; }

    public virtual DbSet<AgentVersion> AgentVersions { get; set; }

    public virtual DbSet<AiGeneration> AiGenerations { get; set; }

    public virtual DbSet<AppUser> AppUsers { get; set; }

    public virtual DbSet<AuditEvent> AuditEvents { get; set; }

    public virtual DbSet<Authority> Authorities { get; set; }

    public virtual DbSet<Briefing> Briefings { get; set; }

    public virtual DbSet<BriefingItem> BriefingItems { get; set; }

    public virtual DbSet<CalendarFeed> CalendarFeeds { get; set; }

    public virtual DbSet<CaseObligationLink> CaseObligationLinks { get; set; }

    public virtual DbSet<CaseSubStatus> CaseSubStatuses { get; set; }

    public virtual DbSet<CaseSubStatusLabel> CaseSubStatusLabels { get; set; }

    public virtual DbSet<CaseTransition> CaseTransitions { get; set; }

    public virtual DbSet<ChangeCase> ChangeCases { get; set; }

    public virtual DbSet<ChangeDocument> ChangeDocuments { get; set; }

    public virtual DbSet<ChangeEvent> ChangeEvents { get; set; }

    public virtual DbSet<ChangeObligation> ChangeObligations { get; set; }

    public virtual DbSet<ChangeTerm> ChangeTerms { get; set; }

    public virtual DbSet<ChangeType> ChangeTypes { get; set; }

    public virtual DbSet<ChangeTypeLabel> ChangeTypeLabels { get; set; }

    public virtual DbSet<CloseReason> CloseReasons { get; set; }

    public virtual DbSet<CloseReasonLabel> CloseReasonLabels { get; set; }

    public virtual DbSet<Comment> Comments { get; set; }

    public virtual DbSet<CommentMention> CommentMentions { get; set; }

    public virtual DbSet<CommentRevision> CommentRevisions { get; set; }

    public virtual DbSet<ComplianceAssessment> ComplianceAssessments { get; set; }

    public virtual DbSet<ComplianceStatus> ComplianceStatuses { get; set; }

    public virtual DbSet<ComplianceStatusLabel> ComplianceStatusLabels { get; set; }

    public virtual DbSet<ContentLanguage> ContentLanguages { get; set; }

    public virtual DbSet<DismissalReason> DismissalReasons { get; set; }

    public virtual DbSet<DismissalReasonLabel> DismissalReasonLabels { get; set; }

    public virtual DbSet<DutyOccurrence> DutyOccurrences { get; set; }

    public virtual DbSet<DutyType> DutyTypes { get; set; }

    public virtual DbSet<DutyTypeLabel> DutyTypeLabels { get; set; }

    public virtual DbSet<EffortSize> EffortSizes { get; set; }

    public virtual DbSet<EffortSizeLabel> EffortSizeLabels { get; set; }

    public virtual DbSet<EmailMessage> EmailMessages { get; set; }

    public virtual DbSet<EntityScopeExclusion> EntityScopeExclusions { get; set; }

    public virtual DbSet<EvalQuestion> EvalQuestions { get; set; }

    public virtual DbSet<EvalRun> EvalRuns { get; set; }

    public virtual DbSet<Evidence> Evidences { get; set; }

    public virtual DbSet<ExportJob> ExportJobs { get; set; }

    public virtual DbSet<Feedback> Feedbacks { get; set; }

    public virtual DbSet<FeedbackCategory> FeedbackCategories { get; set; }

    public virtual DbSet<FeedbackCategoryLabel> FeedbackCategoryLabels { get; set; }

    public virtual DbSet<FeedbackStatus> FeedbackStatuses { get; set; }

    public virtual DbSet<FeedbackStatusLabel> FeedbackStatusLabels { get; set; }

    public virtual DbSet<Flag> Flags { get; set; }

    public virtual DbSet<FlagLabel> FlagLabels { get; set; }

    public virtual DbSet<FootprintChangeAdd> FootprintChangeAdds { get; set; }

    public virtual DbSet<FootprintChangeEntityTerm> FootprintChangeEntityTerms { get; set; }

    public virtual DbSet<FootprintChangeRemove> FootprintChangeRemoves { get; set; }

    public virtual DbSet<FootprintChangeRequest> FootprintChangeRequests { get; set; }

    public virtual DbSet<FootprintChangeScopeItem> FootprintChangeScopeItems { get; set; }

    public virtual DbSet<FootprintHistory> FootprintHistories { get; set; }

    public virtual DbSet<FootprintTerm> FootprintTerms { get; set; }

    public virtual DbSet<Gap> Gaps { get; set; }

    public virtual DbSet<GapSource> GapSources { get; set; }

    public virtual DbSet<GapSourceLabel> GapSourceLabels { get; set; }

    public virtual DbSet<GapStatus> GapStatuses { get; set; }

    public virtual DbSet<GapStatusLabel> GapStatusLabels { get; set; }

    public virtual DbSet<ImpactAssessment> ImpactAssessments { get; set; }

    public virtual DbSet<Instrument> Instruments { get; set; }

    public virtual DbSet<InstrumentLevel> InstrumentLevels { get; set; }

    public virtual DbSet<InstrumentLevelLabel> InstrumentLevelLabels { get; set; }

    public virtual DbSet<InstrumentRelation> InstrumentRelations { get; set; }

    public virtual DbSet<InstrumentSummary> InstrumentSummaries { get; set; }

    public virtual DbSet<InstrumentTitle> InstrumentTitles { get; set; }

    public virtual DbSet<InternalItem> InternalItems { get; set; }

    public virtual DbSet<InternalLink> InternalLinks { get; set; }

    public virtual DbSet<Interpretation> Interpretations { get; set; }

    public virtual DbSet<Jurisdiction> Jurisdictions { get; set; }

    public virtual DbSet<JurisdictionLabel> JurisdictionLabels { get; set; }

    public virtual DbSet<Language> Languages { get; set; }

    public virtual DbSet<LibraryTag> LibraryTags { get; set; }

    public virtual DbSet<LibraryTagLabel> LibraryTagLabels { get; set; }

    public virtual DbSet<Licence> Licences { get; set; }

    public virtual DbSet<LicenceServiceTerm> LicenceServiceTerms { get; set; }

    public virtual DbSet<LinkKind> LinkKinds { get; set; }

    public virtual DbSet<LinkKindLabel> LinkKindLabels { get; set; }

    public virtual DbSet<LoginEvent> LoginEvents { get; set; }

    public virtual DbSet<MachinePrincipal> MachinePrincipals { get; set; }

    public virtual DbSet<Membership> Memberships { get; set; }

    public virtual DbSet<MembershipRole> MembershipRoles { get; set; }

    public virtual DbSet<Notification> Notifications { get; set; }

    public virtual DbSet<Obligation> Obligations { get; set; }

    public virtual DbSet<ObligationProvision> ObligationProvisions { get; set; }

    public virtual DbSet<ObligationRelation> ObligationRelations { get; set; }

    public virtual DbSet<ObligationSummary> ObligationSummaries { get; set; }

    public virtual DbSet<ObligationTag> ObligationTags { get; set; }

    public virtual DbSet<ObligationTerm> ObligationTerms { get; set; }

    public virtual DbSet<ObligationTitle> ObligationTitles { get; set; }

    public virtual DbSet<ObligationVersion> ObligationVersions { get; set; }

    public virtual DbSet<OrgUnit> OrgUnits { get; set; }

    public virtual DbSet<Organisation> Organisations { get; set; }

    public virtual DbSet<OutboxCursor> OutboxCursors { get; set; }

    public virtual DbSet<OutboxEvent> OutboxEvents { get; set; }

    public virtual DbSet<Participant> Participants { get; set; }

    public virtual DbSet<PlatformRole> PlatformRoles { get; set; }

    public virtual DbSet<PlatformRoleAssignment> PlatformRoleAssignments { get; set; }

    public virtual DbSet<PlatformRoleLabel> PlatformRoleLabels { get; set; }

    public virtual DbSet<ProblemReport> ProblemReports { get; set; }

    public virtual DbSet<Proposal> Proposals { get; set; }

    public virtual DbSet<ProposalBatchRow> ProposalBatchRows { get; set; }

    public virtual DbSet<Provision> Provisions { get; set; }

    public virtual DbSet<ProvisionKind> ProvisionKinds { get; set; }

    public virtual DbSet<ProvisionKindLabel> ProvisionKindLabels { get; set; }

    public virtual DbSet<ProvisionText> ProvisionTexts { get; set; }

    public virtual DbSet<ProvisionVersion> ProvisionVersions { get; set; }

    public virtual DbSet<RecurringDuty> RecurringDuties { get; set; }

    public virtual DbSet<RegisterEntry> RegisterEntries { get; set; }

    public virtual DbSet<RegisterLookup> RegisterLookups { get; set; }

    public virtual DbSet<RegulatoryChange> RegulatoryChanges { get; set; }

    public virtual DbSet<RejectionReason> RejectionReasons { get; set; }

    public virtual DbSet<RejectionReasonLabel> RejectionReasonLabels { get; set; }

    public virtual DbSet<RelationType> RelationTypes { get; set; }

    public virtual DbSet<RelationTypeLabel> RelationTypeLabels { get; set; }

    public virtual DbSet<ResearchRequest> ResearchRequests { get; set; }

    public virtual DbSet<RiskAcceptanceReason> RiskAcceptanceReasons { get; set; }

    public virtual DbSet<RiskAcceptanceReasonLabel> RiskAcceptanceReasonLabels { get; set; }

    public virtual DbSet<RiskRating> RiskRatings { get; set; }

    public virtual DbSet<RiskRatingLabel> RiskRatingLabels { get; set; }

    public virtual DbSet<ScopeItem> ScopeItems { get; set; }

    public virtual DbSet<SearchChunk> SearchChunks { get; set; }

    public virtual DbSet<SecurityPolicy> SecurityPolicies { get; set; }

    public virtual DbSet<SoaUnit> SoaUnits { get; set; }

    public virtual DbSet<Source> Sources { get; set; }

    public virtual DbSet<SourceCheck> SourceChecks { get; set; }

    public virtual DbSet<SourceKind> SourceKinds { get; set; }

    public virtual DbSet<SourceKindLabel> SourceKindLabels { get; set; }

    public virtual DbSet<StepUpEvent> StepUpEvents { get; set; }

    public virtual DbSet<Tagging> Taggings { get; set; }

    public virtual DbSet<TaxonomyTerm> TaxonomyTerms { get; set; }

    public virtual DbSet<TaxonomyTermLabel> TaxonomyTermLabels { get; set; }

    public virtual DbSet<Team> Teams { get; set; }

    public virtual DbSet<TeamLabel> TeamLabels { get; set; }

    public virtual DbSet<TeamMember> TeamMembers { get; set; }

    public virtual DbSet<TenantAgent> TenantAgents { get; set; }

    public virtual DbSet<TenantAgentBudget> TenantAgentBudgets { get; set; }

    public virtual DbSet<TenantObligation> TenantObligations { get; set; }

    public virtual DbSet<TenantObligationScope> TenantObligationScopes { get; set; }

    public virtual DbSet<TenantProduct> TenantProducts { get; set; }

    public virtual DbSet<TenantProductTerm> TenantProductTerms { get; set; }

    public virtual DbSet<TenantReach> TenantReaches { get; set; }

    public virtual DbSet<TenantReachRequest> TenantReachRequests { get; set; }

    public virtual DbSet<TenantRole> TenantRoles { get; set; }

    public virtual DbSet<TenantRoleLabel> TenantRoleLabels { get; set; }

    public virtual DbSet<TenantTag> TenantTags { get; set; }

    public virtual DbSet<TenantTagLabel> TenantTagLabels { get; set; }

    public virtual DbSet<TermDimension> TermDimensions { get; set; }

    public virtual DbSet<TermDimensionLabel> TermDimensionLabels { get; set; }

    public virtual DbSet<Urgency> Urgencies { get; set; }

    public virtual DbSet<UrgencyLabel> UrgencyLabels { get; set; }

    public virtual DbSet<UserSession> UserSessions { get; set; }

    public virtual DbSet<Verification> Verifications { get; set; }

    public virtual DbSet<VocabularySuggestion> VocabularySuggestions { get; set; }

    public virtual DbSet<WatchedMarket> WatchedMarkets { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder
            .HasPostgresExtension("citext")
            .HasPostgresExtension("pg_trgm")
            .HasPostgresExtension("vector");

        modelBuilder.Entity<CaseAction>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("action_pkey");

            entity.ToTable("action");

            entity.HasIndex(e => e.CaseId, "action_case_id_e901a59c");

            entity.HasIndex(e => e.CreatedById, "action_created_by_id_1ccc6e3d");

            entity.HasIndex(e => e.DoneById, "action_done_by_id_729bd03b");

            entity.HasIndex(e => e.DueDate, "action_open_due_idx").HasFilter("((done_at IS NULL) AND (removed_at IS NULL))");

            entity.HasIndex(e => e.OwnerId, "action_owner_id_72db5059");

            entity.HasIndex(e => e.RemovedById, "action_removed_by_id_80182509");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CaseId).HasColumnName("case_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.CreatedById).HasColumnName("created_by_id");
            entity.Property(e => e.DoneAt).HasColumnName("done_at");
            entity.Property(e => e.DoneById).HasColumnName("done_by_id");
            entity.Property(e => e.DueDate).HasColumnName("due_date");
            entity.Property(e => e.OwnerId).HasColumnName("owner_id");
            entity.Property(e => e.RemovedAt).HasColumnName("removed_at");
            entity.Property(e => e.RemovedById).HasColumnName("removed_by_id");
            entity.Property(e => e.Title).HasColumnName("title");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.Case).WithMany(p => p.Actions)
                .HasForeignKey(d => d.CaseId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("action_case_id_e901a59c_fk_change_case_id");

            entity.HasOne(d => d.CreatedBy).WithMany(p => p.ActionCreatedBies)
                .HasForeignKey(d => d.CreatedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("action_created_by_id_1ccc6e3d_fk_app_user_id");

            entity.HasOne(d => d.CreatedByNavigation).WithMany(p => p.ActionCreatedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.CreatedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("action_created_by_id_same_tenant");

            entity.HasOne(d => d.DoneBy).WithMany(p => p.ActionDoneBies)
                .HasForeignKey(d => d.DoneById)
                .HasConstraintName("action_done_by_id_729bd03b_fk_app_user_id");

            entity.HasOne(d => d.DoneByNavigation).WithMany(p => p.ActionDoneByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.DoneById)
                .HasConstraintName("action_done_by_id_same_tenant");

            entity.HasOne(d => d.Owner).WithMany(p => p.ActionOwners)
                .HasForeignKey(d => d.OwnerId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("action_owner_id_72db5059_fk_app_user_id");

            entity.HasOne(d => d.OwnerNavigation).WithMany(p => p.ActionOwnerNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.OwnerId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("action_owner_id_same_tenant");

            entity.HasOne(d => d.RemovedBy).WithMany(p => p.ActionRemovedBies)
                .HasForeignKey(d => d.RemovedById)
                .HasConstraintName("action_removed_by_id_80182509_fk_app_user_id");

            entity.HasOne(d => d.RemovedByNavigation).WithMany(p => p.ActionRemovedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.RemovedById)
                .HasConstraintName("action_removed_by_id_same_tenant");
        });

        modelBuilder.Entity<Agent>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("agent_pkey");

            entity.ToTable("agent");

            entity.HasIndex(e => e.Key, "agent_key_f3071720_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "agent_key_key").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.CurrentVersion).HasColumnName("current_version");
            entity.Property(e => e.DefaultCadence)
                .HasMaxLength(16)
                .HasColumnName("default_cadence");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(16)
                .HasColumnName("kind");
            entity.Property(e => e.PlatformEffort)
                .HasMaxLength(16)
                .HasColumnName("platform_effort");
            entity.Property(e => e.PlatformModel)
                .HasMaxLength(64)
                .HasColumnName("platform_model");
            entity.Property(e => e.PlatformMonthlyBudget)
                .HasPrecision(10, 2)
                .HasColumnName("platform_monthly_budget");
            entity.Property(e => e.PlatformScope)
                .HasColumnType("jsonb")
                .HasColumnName("platform_scope");
            entity.Property(e => e.Runtime)
                .HasMaxLength(16)
                .HasColumnName("runtime");
            entity.Property(e => e.Scope)
                .HasMaxLength(16)
                .HasColumnName("scope");
            entity.Property(e => e.TenantConfigurable).HasColumnName("tenant_configurable");
            entity.Property(e => e.WritesTo)
                .HasMaxLength(16)
                .HasColumnName("writes_to");
        });

        modelBuilder.Entity<AgentAccess>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("agent_access_pkey");

            entity.ToTable("agent_access");

            entity.HasIndex(e => e.CreatedById, "agent_access_created_by_id_b8c98d5e");

            entity.HasIndex(e => e.OwnerTeamId, "agent_access_owner_team_id_73da4e8c");

            entity.HasIndex(e => e.RevokedById, "agent_access_revoked_by_id_4c9f09d5");

            entity.HasIndex(e => e.Id, "agent_access_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.CreatedById).HasColumnName("created_by_id");
            entity.Property(e => e.Name)
                .HasMaxLength(200)
                .HasColumnName("name");
            entity.Property(e => e.OwnerTeamId).HasColumnName("owner_team_id");
            entity.Property(e => e.Purpose).HasColumnName("purpose");
            entity.Property(e => e.RevokedAt).HasColumnName("revoked_at");
            entity.Property(e => e.RevokedById).HasColumnName("revoked_by_id");
            entity.Property(e => e.TenantReach).HasColumnName("tenant_reach");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.CreatedBy).WithMany(p => p.AgentAccessCreatedBies)
                .HasForeignKey(d => d.CreatedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("agent_access_created_by_id_b8c98d5e_fk_app_user_id");

            entity.HasOne(d => d.CreatedByNavigation).WithMany(p => p.AgentAccessCreatedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.CreatedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("agent_access_created_by_id_same_tenant");

            entity.HasOne(d => d.OwnerTeam).WithMany(p => p.AgentAccesses)
                .HasForeignKey(d => d.OwnerTeamId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("agent_access_owner_team_id_73da4e8c_fk_team_id");

            entity.HasOne(d => d.RevokedBy).WithMany(p => p.AgentAccessRevokedBies)
                .HasForeignKey(d => d.RevokedById)
                .HasConstraintName("agent_access_revoked_by_id_4c9f09d5_fk_app_user_id");

            entity.HasOne(d => d.RevokedByNavigation).WithMany(p => p.AgentAccessRevokedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.RevokedById)
                .HasConstraintName("agent_access_revoked_by_id_same_tenant");
        });

        modelBuilder.Entity<AgentAccessCall>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("agent_access_call_pkey");

            entity.ToTable("agent_access_call");

            entity.HasIndex(e => e.ActingUserId, "agent_access_call_acting_user_id_84034b55");

            entity.HasIndex(e => e.AgentAccessId, "agent_access_call_agent_access_id_445520d8");

            entity.HasIndex(e => e.MachinePrincipalId, "agent_access_call_api_key_id_61d8e4d2");

            entity.HasIndex(e => new { e.AgentAccessId, e.At }, "agent_access_call_entry_idx").IsDescending(false, true);

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.ActingUserId).HasColumnName("acting_user_id");
            entity.Property(e => e.AgentAccessId).HasColumnName("agent_access_id");
            entity.Property(e => e.At).HasColumnName("at");
            entity.Property(e => e.DurationMs).HasColumnName("duration_ms");
            entity.Property(e => e.Filters)
                .HasColumnType("jsonb")
                .HasColumnName("filters");
            entity.Property(e => e.MachinePrincipalId).HasColumnName("machine_principal_id");
            entity.Property(e => e.RecordCount).HasColumnName("record_count");
            entity.Property(e => e.ScopeNarrowed).HasColumnName("scope_narrowed");
            entity.Property(e => e.ScopeTerms)
                .HasColumnType("jsonb")
                .HasColumnName("scope_terms");
            entity.Property(e => e.Scopes)
                .HasColumnType("character varying(32)[]")
                .HasColumnName("scopes");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.Tool)
                .HasMaxLength(120)
                .HasColumnName("tool");

            entity.HasOne(d => d.ActingUser).WithMany(p => p.AgentAccessCalls)
                .HasForeignKey(d => d.ActingUserId)
                .HasConstraintName("agent_access_call_acting_user_id_84034b55_fk_app_user_id");

            entity.HasOne(d => d.ActingUserNavigation).WithMany(p => p.AgentAccessCalls)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.ActingUserId)
                .HasConstraintName("agent_access_call_acting_user_id_same_tenant");

            entity.HasOne(d => d.AgentAccess).WithMany(p => p.AgentAccessCalls)
                .HasForeignKey(d => d.AgentAccessId)
                .HasConstraintName("agent_access_call_agent_access_id_445520d8_fk_agent_access_id");

            entity.HasOne(d => d.MachinePrincipal).WithMany(p => p.AgentAccessCalls)
                .HasForeignKey(d => d.MachinePrincipalId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("agent_access_call_machine_principal_fk");
        });

        modelBuilder.Entity<AgentAccessDepartment>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("agent_access_department_pkey");

            entity.ToTable("agent_access_department");

            entity.HasIndex(e => e.AgentAccessId, "agent_access_department_agent_access_id_97024cb8");

            entity.HasIndex(e => e.DepartmentId, "agent_access_department_department_id_cd57b2e8");

            entity.HasIndex(e => new { e.AgentAccessId, e.DepartmentId }, "agent_access_department_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AgentAccessId).HasColumnName("agent_access_id");
            entity.Property(e => e.DepartmentId).HasColumnName("department_id");

            entity.HasOne(d => d.AgentAccess).WithMany(p => p.AgentAccessDepartments)
                .HasForeignKey(d => d.AgentAccessId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("agent_access_departm_agent_access_id_97024cb8_fk_agent_acc");

            entity.HasOne(d => d.Department).WithMany(p => p.AgentAccessDepartments)
                .HasForeignKey(d => d.DepartmentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("agent_access_department_department_id_cd57b2e8_fk_org_unit_id");
        });

        modelBuilder.Entity<AgentAccessProduct>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("agent_access_product_pkey");

            entity.ToTable("agent_access_product");

            entity.HasIndex(e => e.AgentAccessId, "agent_access_product_agent_access_id_39e0d7c7");

            entity.HasIndex(e => e.ProductId, "agent_access_product_product_id_458b29c3");

            entity.HasIndex(e => new { e.AgentAccessId, e.ProductId }, "agent_access_product_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AgentAccessId).HasColumnName("agent_access_id");
            entity.Property(e => e.ProductId).HasColumnName("product_id");

            entity.HasOne(d => d.AgentAccess).WithMany(p => p.AgentAccessProducts)
                .HasForeignKey(d => d.AgentAccessId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("agent_access_product_agent_access_id_39e0d7c7_fk_agent_acc");

            entity.HasOne(d => d.Product).WithMany(p => p.AgentAccessProducts)
                .HasForeignKey(d => d.ProductId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("agent_access_product_product_id_458b29c3_fk_tenant_product_id");
        });

        modelBuilder.Entity<AgentRun>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("agent_run_pkey");

            entity.ToTable("agent_run");

            entity.HasIndex(e => e.AgentId, "agent_run_agent_id_c7f96759");

            entity.HasIndex(e => e.AgentVersionId, "agent_run_agent_version_id_47ed4757");

            entity.HasIndex(e => e.MachinePrincipalId, "agent_run_api_key_id_062c457d");

            entity.HasIndex(e => new { e.MachinePrincipalId, e.IdempotencyKey }, "agent_run_idempotency_unique")
                .IsUnique()
                .HasFilter("(NOT ((idempotency_key)::text = ''::text))");

            entity.HasIndex(e => e.InterruptedById, "agent_run_interrupted_by_id_78465308");

            entity.HasIndex(e => e.RequestedById, "agent_run_requested_by_id_659d3fa3");

            entity.HasIndex(e => e.ResearchRequestId, "agent_run_research_request_id_85ab8df9");

            entity.HasIndex(e => e.TenantAgentId, "agent_run_tenant_agent_id_6c15a3fe");

            entity.HasIndex(e => e.StartedAt, "agent_run_tenant_idx").IsDescending();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AgentId).HasColumnName("agent_id");
            entity.Property(e => e.AgentVersionId).HasColumnName("agent_version_id");
            entity.Property(e => e.BudgetLimit)
                .HasPrecision(10, 2)
                .HasColumnName("budget_limit");
            entity.Property(e => e.Cost)
                .HasPrecision(10, 4)
                .HasColumnName("cost");
            entity.Property(e => e.Error).HasColumnName("error");
            entity.Property(e => e.ExternalSessionId)
                .HasMaxLength(200)
                .HasColumnName("external_session_id");
            entity.Property(e => e.FinishedAt).HasColumnName("finished_at");
            entity.Property(e => e.IdempotencyKey)
                .HasMaxLength(200)
                .HasColumnName("idempotency_key");
            entity.Property(e => e.InterruptedAt).HasColumnName("interrupted_at");
            entity.Property(e => e.InterruptedById).HasColumnName("interrupted_by_id");
            entity.Property(e => e.MachinePrincipalId).HasColumnName("machine_principal_id");
            entity.Property(e => e.Model)
                .HasMaxLength(120)
                .HasColumnName("model");
            entity.Property(e => e.OutputRef)
                .HasMaxLength(500)
                .HasColumnName("output_ref");
            entity.Property(e => e.PipelineVersion)
                .HasMaxLength(40)
                .HasColumnName("pipeline_version");
            entity.Property(e => e.RequestedById).HasColumnName("requested_by_id");
            entity.Property(e => e.ResearchRequestId).HasColumnName("research_request_id");
            entity.Property(e => e.Scope)
                .HasColumnType("jsonb")
                .HasColumnName("scope");
            entity.Property(e => e.StartedAt).HasColumnName("started_at");
            entity.Property(e => e.Stats)
                .HasColumnType("jsonb")
                .HasColumnName("stats");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.TenantAgentId).HasColumnName("tenant_agent_id");
            entity.Property(e => e.TokensIn).HasColumnName("tokens_in");
            entity.Property(e => e.TokensOut).HasColumnName("tokens_out");
            entity.Property(e => e.Trigger)
                .HasMaxLength(16)
                .HasColumnName("trigger");

            entity.HasOne(d => d.Agent).WithMany(p => p.AgentRuns)
                .HasForeignKey(d => d.AgentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("agent_run_agent_id_c7f96759_fk_agent_id");

            entity.HasOne(d => d.AgentVersion).WithMany(p => p.AgentRuns)
                .HasForeignKey(d => d.AgentVersionId)
                .HasConstraintName("agent_run_agent_version_id_47ed4757_fk_agent_version_id");

            entity.HasOne(d => d.InterruptedBy).WithMany(p => p.AgentRunInterruptedBies)
                .HasForeignKey(d => d.InterruptedById)
                .HasConstraintName("agent_run_interrupted_by_id_78465308_fk_app_user_id");

            entity.HasOne(d => d.MachinePrincipal).WithMany(p => p.AgentRuns)
                .HasForeignKey(d => d.MachinePrincipalId)
                .HasConstraintName("agent_run_machine_principal_fk");

            entity.HasOne(d => d.RequestedBy).WithMany(p => p.AgentRunRequestedBies)
                .HasForeignKey(d => d.RequestedById)
                .HasConstraintName("agent_run_requested_by_id_659d3fa3_fk_app_user_id");

            entity.HasOne(d => d.ResearchRequest).WithMany(p => p.AgentRuns)
                .HasForeignKey(d => d.ResearchRequestId)
                .HasConstraintName("agent_run_research_request_id_85ab8df9_fk_research_request_id");

            entity.HasOne(d => d.TenantAgent).WithMany(p => p.AgentRuns)
                .HasForeignKey(d => d.TenantAgentId)
                .HasConstraintName("agent_run_tenant_agent_id_6c15a3fe_fk_tenant_agent_id");
        });

        modelBuilder.Entity<AgentVersion>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("agent_version_pkey");

            entity.ToTable("agent_version");

            entity.HasIndex(e => e.AgentId, "agent_version_agent_id_fe40f9d7");

            entity.HasIndex(e => e.PublishedById, "agent_version_published_by_id_608316f8");

            entity.HasIndex(e => new { e.AgentId, e.VersionNumber }, "agent_version_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AgentId).HasColumnName("agent_id");
            entity.Property(e => e.ChangeNote).HasColumnName("change_note");
            entity.Property(e => e.Model)
                .HasMaxLength(120)
                .HasColumnName("model");
            entity.Property(e => e.PromptPath)
                .HasMaxLength(300)
                .HasColumnName("prompt_path");
            entity.Property(e => e.PublishedAt).HasColumnName("published_at");
            entity.Property(e => e.PublishedById).HasColumnName("published_by_id");
            entity.Property(e => e.RetiredAt).HasColumnName("retired_at");
            entity.Property(e => e.Tools)
                .HasColumnType("jsonb")
                .HasColumnName("tools");
            entity.Property(e => e.VersionNumber).HasColumnName("version_number");

            entity.HasOne(d => d.Agent).WithMany(p => p.AgentVersions)
                .HasForeignKey(d => d.AgentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("agent_version_agent_id_fe40f9d7_fk_agent_id");

            entity.HasOne(d => d.PublishedBy).WithMany(p => p.AgentVersions)
                .HasForeignKey(d => d.PublishedById)
                .HasConstraintName("agent_version_published_by_id_608316f8_fk_app_user_id");
        });

        modelBuilder.Entity<AiGeneration>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("ai_generation_pkey");

            entity.ToTable("ai_generation");

            entity.HasIndex(e => e.AgentRunId, "ai_generation_agent_run_id_87170f00");

            entity.HasIndex(e => e.AskerId, "ai_generation_asker_id_fce8d1cb");

            entity.HasIndex(e => e.ReviewedById, "ai_generation_reviewed_by_id_3d7b687f");

            entity.HasIndex(e => new { e.SubjectType, e.SubjectId }, "ai_generation_subject_idx");

            entity.HasIndex(e => e.CreatedAt, "ai_generation_tenant_idx").IsDescending();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AgentRunId).HasColumnName("agent_run_id");
            entity.Property(e => e.AskerId).HasColumnName("asker_id");
            entity.Property(e => e.Citations)
                .HasColumnType("jsonb")
                .HasColumnName("citations");
            entity.Property(e => e.CostMinor).HasColumnName("cost_minor");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.Feedback)
                .HasMaxLength(16)
                .HasColumnName("feedback");
            entity.Property(e => e.FeedbackNote).HasColumnName("feedback_note");
            entity.Property(e => e.InputTokens).HasColumnName("input_tokens");
            entity.Property(e => e.Model)
                .HasMaxLength(200)
                .HasColumnName("model");
            entity.Property(e => e.ModelMetadataReportedByAgent).HasColumnName("model_metadata_reported_by_agent");
            entity.Property(e => e.ModelVersion)
                .HasMaxLength(120)
                .HasColumnName("model_version");
            entity.Property(e => e.Output).HasColumnName("output");
            entity.Property(e => e.OutputTokens).HasColumnName("output_tokens");
            entity.Property(e => e.PromptHash)
                .HasMaxLength(128)
                .HasColumnName("prompt_hash");
            entity.Property(e => e.PromptTemplate)
                .HasMaxLength(200)
                .HasColumnName("prompt_template");
            entity.Property(e => e.Purpose)
                .HasMaxLength(32)
                .HasColumnName("purpose");
            entity.Property(e => e.ReviewedAt).HasColumnName("reviewed_at");
            entity.Property(e => e.ReviewedById).HasColumnName("reviewed_by_id");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.StopReason)
                .HasMaxLength(64)
                .HasColumnName("stop_reason");
            entity.Property(e => e.SubjectId).HasColumnName("subject_id");
            entity.Property(e => e.SubjectType)
                .HasMaxLength(32)
                .HasColumnName("subject_type");

            entity.HasOne(d => d.AgentRun).WithMany(p => p.AiGenerations)
                .HasForeignKey(d => d.AgentRunId)
                .HasConstraintName("ai_generation_agent_run_id_87170f00_fk_agent_run_id");

            entity.HasOne(d => d.Asker).WithMany(p => p.AiGenerationAskers)
                .HasForeignKey(d => d.AskerId)
                .HasConstraintName("ai_generation_asker_id_fce8d1cb_fk_app_user_id");

            entity.HasOne(d => d.ReviewedBy).WithMany(p => p.AiGenerationReviewedBies)
                .HasForeignKey(d => d.ReviewedById)
                .HasConstraintName("ai_generation_reviewed_by_id_3d7b687f_fk_app_user_id");
        });

        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("app_user_pkey");

            entity.ToTable("app_user");

            entity.HasIndex(e => e.Email, "app_user_email_key").IsUnique();

            entity.HasIndex(e => e.EntraOid, "app_user_entra_oid_unique").IsUnique();

            entity.HasIndex(e => e.LocaleId, "app_user_locale_id_a804377a");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.DeactivatedAt).HasColumnName("deactivated_at");
            entity.Property(e => e.Email)
                .HasColumnType("citext")
                .HasColumnName("email");
            entity.Property(e => e.EntraOid).HasColumnName("entra_oid");
            entity.Property(e => e.LastSeenAt).HasColumnName("last_seen_at");
            entity.Property(e => e.LocaleId).HasColumnName("locale_id");
            entity.Property(e => e.Name)
                .HasMaxLength(200)
                .HasColumnName("name");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");

            entity.HasOne(d => d.Locale).WithMany(p => p.AppUsers)
                .HasForeignKey(d => d.LocaleId)
                .HasConstraintName("app_user_locale_id_a804377a_fk_language_id");
        });

        modelBuilder.Entity<AuditEvent>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("audit_event_pkey");

            entity.ToTable("audit_event");

            entity.HasIndex(e => new { e.SubjectType, e.SubjectId }, "audit_event_subject");

            entity.HasIndex(e => e.Created, "audit_event_tenant_created");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Action)
                .HasMaxLength(100)
                .HasColumnName("action");
            entity.Property(e => e.ActorId).HasColumnName("actor_id");
            entity.Property(e => e.ActorLabel)
                .HasMaxLength(200)
                .HasColumnName("actor_label");
            entity.Property(e => e.ActorType)
                .HasMaxLength(16)
                .HasColumnName("actor_type");
            entity.Property(e => e.After)
                .HasColumnType("jsonb")
                .HasColumnName("after");
            entity.Property(e => e.Before)
                .HasColumnType("jsonb")
                .HasColumnName("before");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.RequestId)
                .HasMaxLength(128)
                .HasColumnName("request_id");
            entity.Property(e => e.StepUpEventId).HasColumnName("step_up_event_id");
            entity.Property(e => e.SubjectId).HasColumnName("subject_id");
            entity.Property(e => e.SubjectTitle)
                .HasMaxLength(500)
                .HasColumnName("subject_title");
            entity.Property(e => e.SubjectType)
                .HasMaxLength(64)
                .HasColumnName("subject_type");
            entity.Property(e => e.Summary)
                .HasMaxLength(1000)
                .HasColumnName("summary");
        });

        modelBuilder.Entity<Authority>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("authority_pkey");

            entity.ToTable("authority");

            entity.HasIndex(e => e.JurisdictionId, "authority_jurisdiction_id_1e3cc62c");

            entity.HasIndex(e => e.Key, "authority_key_ec97f097_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "authority_key_key").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.JurisdictionId).HasColumnName("jurisdiction_id");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Name)
                .HasMaxLength(200)
                .HasColumnName("name");
            entity.Property(e => e.ShortName)
                .HasMaxLength(40)
                .HasColumnName("short_name");
            entity.Property(e => e.Url)
                .HasMaxLength(2000)
                .HasColumnName("url");

            entity.HasOne(d => d.Jurisdiction).WithMany(p => p.Authorities)
                .HasForeignKey(d => d.JurisdictionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("authority_jurisdiction_id_1e3cc62c_fk_jurisdiction_id");
        });

        modelBuilder.Entity<Briefing>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("briefing_pkey");

            entity.ToTable("briefing");

            entity.HasIndex(e => e.WeekStart, "briefing_one_per_week").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.EmailSentAt).HasColumnName("email_sent_at");
            entity.Property(e => e.GeneratedAt).HasColumnName("generated_at");
            entity.Property(e => e.WeekStart).HasColumnName("week_start");
        });

        modelBuilder.Entity<BriefingItem>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("briefing_item_pkey");

            entity.ToTable("briefing_item");

            entity.HasIndex(e => e.BriefingId, "briefing_item_briefing_id_92006d48");

            entity.HasIndex(e => e.CaseId, "briefing_item_case_id_c8be87dc");

            entity.HasIndex(e => new { e.BriefingId, e.CaseId }, "briefing_item_one_per_case").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.BriefingId).HasColumnName("briefing_id");
            entity.Property(e => e.CaseId).HasColumnName("case_id");
            entity.Property(e => e.Rank).HasColumnName("rank");

            entity.HasOne(d => d.Briefing).WithMany(p => p.BriefingItems)
                .HasForeignKey(d => d.BriefingId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("briefing_item_briefing_id_92006d48_fk_briefing_id");

            entity.HasOne(d => d.Case).WithMany(p => p.BriefingItems)
                .HasForeignKey(d => d.CaseId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("briefing_item_case_id_c8be87dc_fk_change_case_id");
        });

        modelBuilder.Entity<CalendarFeed>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("calendar_feed_pkey");

            entity.ToTable("calendar_feed");

            entity.HasIndex(e => e.UserId, "calendar_feed_owner_idx");

            entity.HasIndex(e => e.TokenPrefix, "calendar_feed_token_prefix_962118e0_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.TokenPrefix, "calendar_feed_token_prefix_key").IsUnique();

            entity.HasIndex(e => e.UserId, "calendar_feed_user_id_36b0262f");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.LastUsedAt).HasColumnName("last_used_at");
            entity.Property(e => e.RevokedAt).HasColumnName("revoked_at");
            entity.Property(e => e.TokenHash)
                .HasMaxLength(64)
                .HasColumnName("token_hash");
            entity.Property(e => e.TokenPrefix)
                .HasMaxLength(16)
                .HasColumnName("token_prefix");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.User).WithMany(p => p.CalendarFeeds)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("calendar_feed_user_id_36b0262f_fk_app_user_id");
        });

        modelBuilder.Entity<CaseObligationLink>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("case_obligation_link_pkey");

            entity.ToTable("case_obligation_link");

            entity.HasIndex(e => e.CaseId, "case_obligation_link_case_id_ba20141c");

            entity.HasIndex(e => e.DecidedById, "case_obligation_link_decided_by_id_8529ec3e");

            entity.HasIndex(e => e.ObligationId, "case_obligation_link_obligation_id_20e10b68");

            entity.HasIndex(e => new { e.CaseId, e.ObligationId }, "case_obligation_link_one_decision").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CaseId).HasColumnName("case_id");
            entity.Property(e => e.DecidedAt).HasColumnName("decided_at");
            entity.Property(e => e.DecidedById).HasColumnName("decided_by_id");
            entity.Property(e => e.Decision)
                .HasMaxLength(16)
                .HasColumnName("decision");
            entity.Property(e => e.ObligationId).HasColumnName("obligation_id");

            entity.HasOne(d => d.Case).WithMany(p => p.CaseObligationLinks)
                .HasForeignKey(d => d.CaseId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("case_obligation_link_case_id_ba20141c_fk_change_case_id");

            entity.HasOne(d => d.DecidedBy).WithMany(p => p.CaseObligationLinks)
                .HasForeignKey(d => d.DecidedById)
                .HasConstraintName("case_obligation_link_decided_by_id_8529ec3e_fk_app_user_id");

            entity.HasOne(d => d.DecidedByNavigation).WithMany(p => p.CaseObligationLinks)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.DecidedById)
                .HasConstraintName("case_obligation_link_decided_by_id_same_tenant");

            entity.HasOne(d => d.Obligation).WithMany(p => p.CaseObligationLinks)
                .HasForeignKey(d => d.ObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("case_obligation_link_obligation_id_20e10b68_fk_obligation_id");
        });

        modelBuilder.Entity<CaseSubStatus>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("case_sub_status_pkey");

            entity.ToTable("case_sub_status");

            entity.HasIndex(e => e.Key, "case_sub_status_key_2402e4e8");

            entity.HasIndex(e => e.Key, "case_sub_status_key_2402e4e8_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "case_sub_status_key_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<CaseSubStatusLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("case_sub_status_label_pkey");

            entity.ToTable("case_sub_status_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "case_sub_status_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "case_sub_status_label_vocabulary_id_96f63602");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.CaseSubStatusLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("case_sub_status_labe_vocabulary_id_96f63602_fk_case_sub_");
        });

        modelBuilder.Entity<CaseTransition>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("case_transition_pkey");

            entity.ToTable("case_transition");

            entity.HasIndex(e => e.ByUserId, "case_transition_by_user_id_96bbef20");

            entity.HasIndex(e => e.CaseId, "case_transition_case_id_13a4c49a");

            entity.HasIndex(e => new { e.CaseId, e.At }, "case_transition_idx");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.At).HasColumnName("at");
            entity.Property(e => e.ByUserId).HasColumnName("by_user_id");
            entity.Property(e => e.CaseId).HasColumnName("case_id");
            entity.Property(e => e.FromStatus)
                .HasMaxLength(16)
                .HasColumnName("from_status");
            entity.Property(e => e.Note).HasColumnName("note");
            entity.Property(e => e.ToStatus)
                .HasMaxLength(16)
                .HasColumnName("to_status");

            entity.HasOne(d => d.ByUser).WithMany(p => p.CaseTransitions)
                .HasForeignKey(d => d.ByUserId)
                .HasConstraintName("case_transition_by_user_id_96bbef20_fk_app_user_id");

            entity.HasOne(d => d.ByUserNavigation).WithMany(p => p.CaseTransitions)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.ByUserId)
                .HasConstraintName("case_transition_by_user_id_same_tenant");

            entity.HasOne(d => d.Case).WithMany(p => p.CaseTransitions)
                .HasForeignKey(d => d.CaseId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("case_transition_case_id_13a4c49a_fk_change_case_id");
        });

        modelBuilder.Entity<ChangeCase>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("change_case_pkey");

            entity.ToTable("change_case");

            entity.HasIndex(e => e.ChangeId, "change_case_change_id_ce77bacb");

            entity.HasIndex(e => e.CloseReasonId, "change_case_close_reason_id_79640caf");

            entity.HasIndex(e => e.DismissedById, "change_case_dismissed_by_id_eac35138");

            entity.HasIndex(e => e.DismissedReasonId, "change_case_dismissed_reason_id_d0d58e42");

            entity.HasIndex(e => e.ChangeId, "change_case_one_per_tenant").IsUnique();

            entity.HasIndex(e => e.OwnerId, "change_case_owner_id_7fe1660f");

            entity.HasIndex(e => e.OwnerId, "change_case_owner_idx").HasFilter("(NOT ((status)::text = ANY (ARRAY[('closed'::character varying)::text, ('dismissed'::character varying)::text])))");

            entity.HasIndex(e => e.OwnerTeamId, "change_case_owner_team_id_c5667b72");

            entity.HasIndex(e => new { e.Status, e.UrgencyId }, "change_case_queue_idx");

            entity.HasIndex(e => e.SignedOffById, "change_case_signed_off_by_id_265b081a");

            entity.HasIndex(e => e.SignoffRequestedById, "change_case_signoff_requested_by_id_8fccff8b");

            entity.HasIndex(e => e.SoWhatConfirmedById, "change_case_so_what_confirmed_by_id_91904138");

            entity.HasIndex(e => e.SubStatusId, "change_case_sub_status_id_e7ab2e37");

            entity.HasIndex(e => e.Id, "change_case_tenant_id_unique").IsUnique();

            entity.HasIndex(e => e.TriagedById, "change_case_triaged_by_id_b59a2ee9");

            entity.HasIndex(e => e.UrgencyId, "change_case_urgency_id_17f302cf");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.BriefingWeek).HasColumnName("briefing_week");
            entity.Property(e => e.ChangeId).HasColumnName("change_id");
            entity.Property(e => e.CloseReasonId).HasColumnName("close_reason_id");
            entity.Property(e => e.ClosedAt).HasColumnName("closed_at");
            entity.Property(e => e.ClosedNote).HasColumnName("closed_note");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.DismissedAt).HasColumnName("dismissed_at");
            entity.Property(e => e.DismissedById).HasColumnName("dismissed_by_id");
            entity.Property(e => e.DismissedReasonId).HasColumnName("dismissed_reason_id");
            entity.Property(e => e.FootprintMatch).HasColumnName("footprint_match");
            entity.Property(e => e.OwnerId).HasColumnName("owner_id");
            entity.Property(e => e.OwnerTeamId).HasColumnName("owner_team_id");
            entity.Property(e => e.SignedOffById).HasColumnName("signed_off_by_id");
            entity.Property(e => e.SignoffRequestedAt).HasColumnName("signoff_requested_at");
            entity.Property(e => e.SignoffRequestedById).HasColumnName("signoff_requested_by_id");
            entity.Property(e => e.SoWhatConfirmed).HasColumnName("so_what_confirmed");
            entity.Property(e => e.SoWhatConfirmedAt).HasColumnName("so_what_confirmed_at");
            entity.Property(e => e.SoWhatConfirmedById).HasColumnName("so_what_confirmed_by_id");
            entity.Property(e => e.SoWhatText).HasColumnName("so_what_text");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.SubStatusId).HasColumnName("sub_status_id");
            entity.Property(e => e.TriageDueAt).HasColumnName("triage_due_at");
            entity.Property(e => e.TriagedAt).HasColumnName("triaged_at");
            entity.Property(e => e.TriagedById).HasColumnName("triaged_by_id");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.UrgencyConfirmed).HasColumnName("urgency_confirmed");
            entity.Property(e => e.UrgencyId).HasColumnName("urgency_id");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.Change).WithOne(p => p.ChangeCase)
                .HasForeignKey<ChangeCase>(d => d.ChangeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("change_case_change_id_ce77bacb_fk_regulatory_change_id");

            entity.HasOne(d => d.CloseReason).WithMany(p => p.ChangeCases)
                .HasForeignKey(d => d.CloseReasonId)
                .HasConstraintName("change_case_close_reason_id_79640caf_fk_close_reason_id");

            entity.HasOne(d => d.DismissedBy).WithMany(p => p.ChangeCaseDismissedBies)
                .HasForeignKey(d => d.DismissedById)
                .HasConstraintName("change_case_dismissed_by_id_eac35138_fk_app_user_id");

            entity.HasOne(d => d.DismissedByNavigation).WithMany(p => p.ChangeCaseDismissedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.DismissedById)
                .HasConstraintName("change_case_dismissed_by_id_same_tenant");

            entity.HasOne(d => d.DismissedReason).WithMany(p => p.ChangeCases)
                .HasForeignKey(d => d.DismissedReasonId)
                .HasConstraintName("change_case_dismissed_reason_id_d0d58e42_fk_dismissal_reason_id");

            entity.HasOne(d => d.Owner).WithMany(p => p.ChangeCaseOwners)
                .HasForeignKey(d => d.OwnerId)
                .HasConstraintName("change_case_owner_id_7fe1660f_fk_app_user_id");

            entity.HasOne(d => d.OwnerNavigation).WithMany(p => p.ChangeCaseOwnerNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.OwnerId)
                .HasConstraintName("change_case_owner_id_same_tenant");

            entity.HasOne(d => d.OwnerTeam).WithMany(p => p.ChangeCases)
                .HasForeignKey(d => d.OwnerTeamId)
                .HasConstraintName("change_case_owner_team_id_c5667b72_fk_team_id");

            entity.HasOne(d => d.SignedOffBy).WithMany(p => p.ChangeCaseSignedOffBies)
                .HasForeignKey(d => d.SignedOffById)
                .HasConstraintName("change_case_signed_off_by_id_265b081a_fk_app_user_id");

            entity.HasOne(d => d.SignedOffByNavigation).WithMany(p => p.ChangeCaseSignedOffByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.SignedOffById)
                .HasConstraintName("change_case_signed_off_by_id_same_tenant");

            entity.HasOne(d => d.SignoffRequestedBy).WithMany(p => p.ChangeCaseSignoffRequestedBies)
                .HasForeignKey(d => d.SignoffRequestedById)
                .HasConstraintName("change_case_signoff_requested_by_id_8fccff8b_fk_app_user_id");

            entity.HasOne(d => d.SignoffRequestedByNavigation).WithMany(p => p.ChangeCaseSignoffRequestedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.SignoffRequestedById)
                .HasConstraintName("change_case_signoff_requested_by_id_same_tenant");

            entity.HasOne(d => d.SoWhatConfirmedBy).WithMany(p => p.ChangeCaseSoWhatConfirmedBies)
                .HasForeignKey(d => d.SoWhatConfirmedById)
                .HasConstraintName("change_case_so_what_confirmed_by_id_91904138_fk_app_user_id");

            entity.HasOne(d => d.SoWhatConfirmedByNavigation).WithMany(p => p.ChangeCaseSoWhatConfirmedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.SoWhatConfirmedById)
                .HasConstraintName("change_case_so_what_confirmed_by_id_same_tenant");

            entity.HasOne(d => d.SubStatus).WithMany(p => p.ChangeCases)
                .HasForeignKey(d => d.SubStatusId)
                .HasConstraintName("change_case_sub_status_id_e7ab2e37_fk_case_sub_status_id");

            entity.HasOne(d => d.TriagedBy).WithMany(p => p.ChangeCaseTriagedBies)
                .HasForeignKey(d => d.TriagedById)
                .HasConstraintName("change_case_triaged_by_id_b59a2ee9_fk_app_user_id");

            entity.HasOne(d => d.TriagedByNavigation).WithMany(p => p.ChangeCaseTriagedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.TriagedById)
                .HasConstraintName("change_case_triaged_by_id_same_tenant");

            entity.HasOne(d => d.Urgency).WithMany(p => p.ChangeCases)
                .HasForeignKey(d => d.UrgencyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("change_case_urgency_id_17f302cf_fk_urgency_id");
        });

        modelBuilder.Entity<ChangeDocument>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("change_document_pkey");

            entity.ToTable("change_document");

            entity.HasIndex(e => e.ChangeId, "change_document_change_id_9c47700f");

            entity.HasIndex(e => new { e.ChangeId, e.Url }, "change_document_url_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.ChangeId).HasColumnName("change_id");
            entity.Property(e => e.ContentHash)
                .HasMaxLength(128)
                .HasColumnName("content_hash");
            entity.Property(e => e.FetchedAt).HasColumnName("fetched_at");
            entity.Property(e => e.IsDuplicate).HasColumnName("is_duplicate");
            entity.Property(e => e.IsPrimary).HasColumnName("is_primary");
            entity.Property(e => e.Publisher)
                .HasMaxLength(200)
                .HasColumnName("publisher");
            entity.Property(e => e.RiskFlags)
                .HasColumnType("character varying(40)[]")
                .HasColumnName("risk_flags");
            entity.Property(e => e.Title)
                .HasMaxLength(500)
                .HasColumnName("title");
            entity.Property(e => e.Url)
                .HasMaxLength(2000)
                .HasColumnName("url");

            entity.HasOne(d => d.Change).WithMany(p => p.ChangeDocuments)
                .HasForeignKey(d => d.ChangeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("change_document_change_id_9c47700f_fk_regulatory_change_id");
        });

        modelBuilder.Entity<ChangeEvent>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("change_event_pkey");

            entity.ToTable("change_event");

            entity.HasIndex(e => e.ChangeId, "change_event_change_id_844210a8");

            entity.HasIndex(e => new { e.ChangeId, e.SortOrder }, "change_event_change_idx");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.ChangeId).HasColumnName("change_id");
            entity.Property(e => e.DatePrecision)
                .HasMaxLength(8)
                .HasColumnName("date_precision");
            entity.Property(e => e.EventDate).HasColumnName("event_date");
            entity.Property(e => e.Label)
                .HasMaxLength(200)
                .HasColumnName("label");
            entity.Property(e => e.Occurred).HasColumnName("occurred");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.SourceUrl)
                .HasMaxLength(2000)
                .HasColumnName("source_url");

            entity.HasOne(d => d.Change).WithMany(p => p.ChangeEvents)
                .HasForeignKey(d => d.ChangeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("change_event_change_id_844210a8_fk_regulatory_change_id");
        });

        modelBuilder.Entity<ChangeObligation>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("change_obligation_pkey");

            entity.ToTable("change_obligation");

            entity.HasIndex(e => e.ChangeId, "change_obligation_change_id_44c07721");

            entity.HasIndex(e => e.ConfirmedByAgentId, "change_obligation_confirmed_by_agent_id_5557b602");

            entity.HasIndex(e => e.ConfirmedByApiKeyId, "change_obligation_confirmed_by_api_key_id_2ed7f13c");

            entity.HasIndex(e => e.ConfirmedById, "change_obligation_confirmed_by_id_93d0acb9");

            entity.HasIndex(e => e.ObligationId, "change_obligation_obligation_id_e3418d06");

            entity.HasIndex(e => e.SuggestedByAgentId, "change_obligation_suggested_by_agent_id_8fe626cd");

            entity.HasIndex(e => e.SuggestedByApiKeyId, "change_obligation_suggested_by_api_key_id_e3ee2ba3");

            entity.HasIndex(e => e.SuggestedById, "change_obligation_suggested_by_id_fdd4007f");

            entity.HasIndex(e => new { e.ChangeId, e.ObligationId }, "change_obligation_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.ChangeId).HasColumnName("change_id");
            entity.Property(e => e.Confidence)
                .HasPrecision(4, 3)
                .HasColumnName("confidence");
            entity.Property(e => e.ConfirmedAt).HasColumnName("confirmed_at");
            entity.Property(e => e.ConfirmedByAgentId).HasColumnName("confirmed_by_agent_id");
            entity.Property(e => e.ConfirmedByApiKeyId).HasColumnName("confirmed_by_api_key_id");
            entity.Property(e => e.ConfirmedById).HasColumnName("confirmed_by_id");
            entity.Property(e => e.ObligationId).HasColumnName("obligation_id");
            entity.Property(e => e.Origin)
                .HasMaxLength(16)
                .HasColumnName("origin");
            entity.Property(e => e.SuggestedByAgentId).HasColumnName("suggested_by_agent_id");
            entity.Property(e => e.SuggestedByApiKeyId).HasColumnName("suggested_by_api_key_id");
            entity.Property(e => e.SuggestedById).HasColumnName("suggested_by_id");

            entity.HasOne(d => d.Change).WithMany(p => p.ChangeObligations)
                .HasForeignKey(d => d.ChangeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("change_obligation_change_id_44c07721_fk_regulatory_change_id");

            entity.HasOne(d => d.ConfirmedByAgent).WithMany(p => p.ChangeObligationConfirmedByAgents)
                .HasForeignKey(d => d.ConfirmedByAgentId)
                .HasConstraintName("change_obligation_confirmed_by_agent_id_5557b602_fk_agent_id");

            entity.HasOne(d => d.ConfirmedBy).WithMany(p => p.ChangeObligationConfirmedBies)
                .HasForeignKey(d => d.ConfirmedById)
                .HasConstraintName("change_obligation_confirmed_by_id_93d0acb9_fk_app_user_id");

            entity.HasOne(d => d.Obligation).WithMany(p => p.ChangeObligations)
                .HasForeignKey(d => d.ObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("change_obligation_obligation_id_e3418d06_fk_obligation_id");

            entity.HasOne(d => d.SuggestedByAgent).WithMany(p => p.ChangeObligationSuggestedByAgents)
                .HasForeignKey(d => d.SuggestedByAgentId)
                .HasConstraintName("change_obligation_suggested_by_agent_id_8fe626cd_fk_agent_id");

            entity.HasOne(d => d.SuggestedBy).WithMany(p => p.ChangeObligationSuggestedBies)
                .HasForeignKey(d => d.SuggestedById)
                .HasConstraintName("change_obligation_suggested_by_id_fdd4007f_fk_app_user_id");
        });

        modelBuilder.Entity<ChangeTerm>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("change_term_pkey");

            entity.ToTable("change_term");

            entity.HasIndex(e => e.ChangeId, "change_term_change_id_e7a74c79");

            entity.HasIndex(e => e.ConfirmedByAgentId, "change_term_confirmed_by_agent_id_085c2f6f");

            entity.HasIndex(e => e.ConfirmedByApiKeyId, "change_term_confirmed_by_api_key_id_7e9b6167");

            entity.HasIndex(e => e.ConfirmedById, "change_term_confirmed_by_id_4c8c3d58");

            entity.HasIndex(e => e.FlagId, "change_term_flag_id_45af71f8");

            entity.HasIndex(e => new { e.ChangeId, e.FlagId }, "change_term_flag_unique").IsUnique();

            entity.HasIndex(e => e.SuggestedByAgentId, "change_term_suggested_by_agent_id_29b9a868");

            entity.HasIndex(e => e.SuggestedByApiKeyId, "change_term_suggested_by_api_key_id_891c49e7");

            entity.HasIndex(e => e.SuggestedById, "change_term_suggested_by_id_27f61c73");

            entity.HasIndex(e => e.TermId, "change_term_term_id_f5492d94");

            entity.HasIndex(e => new { e.ChangeId, e.TermId }, "change_term_term_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.ChangeId).HasColumnName("change_id");
            entity.Property(e => e.Confidence)
                .HasPrecision(4, 3)
                .HasColumnName("confidence");
            entity.Property(e => e.ConfirmedAt).HasColumnName("confirmed_at");
            entity.Property(e => e.ConfirmedByAgentId).HasColumnName("confirmed_by_agent_id");
            entity.Property(e => e.ConfirmedByApiKeyId).HasColumnName("confirmed_by_api_key_id");
            entity.Property(e => e.ConfirmedById).HasColumnName("confirmed_by_id");
            entity.Property(e => e.FlagId).HasColumnName("flag_id");
            entity.Property(e => e.Suggested).HasColumnName("suggested");
            entity.Property(e => e.SuggestedByAgentId).HasColumnName("suggested_by_agent_id");
            entity.Property(e => e.SuggestedByApiKeyId).HasColumnName("suggested_by_api_key_id");
            entity.Property(e => e.SuggestedById).HasColumnName("suggested_by_id");
            entity.Property(e => e.TermId).HasColumnName("term_id");

            entity.HasOne(d => d.Change).WithMany(p => p.ChangeTerms)
                .HasForeignKey(d => d.ChangeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("change_term_change_id_e7a74c79_fk_regulatory_change_id");

            entity.HasOne(d => d.ConfirmedByAgent).WithMany(p => p.ChangeTermConfirmedByAgents)
                .HasForeignKey(d => d.ConfirmedByAgentId)
                .HasConstraintName("change_term_confirmed_by_agent_id_085c2f6f_fk_agent_id");

            entity.HasOne(d => d.ConfirmedBy).WithMany(p => p.ChangeTermConfirmedBies)
                .HasForeignKey(d => d.ConfirmedById)
                .HasConstraintName("change_term_confirmed_by_id_4c8c3d58_fk_app_user_id");

            entity.HasOne(d => d.Flag).WithMany(p => p.ChangeTerms)
                .HasForeignKey(d => d.FlagId)
                .HasConstraintName("change_term_flag_id_45af71f8_fk_flag_id");

            entity.HasOne(d => d.SuggestedByAgent).WithMany(p => p.ChangeTermSuggestedByAgents)
                .HasForeignKey(d => d.SuggestedByAgentId)
                .HasConstraintName("change_term_suggested_by_agent_id_29b9a868_fk_agent_id");

            entity.HasOne(d => d.SuggestedBy).WithMany(p => p.ChangeTermSuggestedBies)
                .HasForeignKey(d => d.SuggestedById)
                .HasConstraintName("change_term_suggested_by_id_27f61c73_fk_app_user_id");

            entity.HasOne(d => d.Term).WithMany(p => p.ChangeTerms)
                .HasForeignKey(d => d.TermId)
                .HasConstraintName("change_term_term_id_f5492d94_fk_taxonomy_term_id");
        });

        modelBuilder.Entity<ChangeType>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("change_type_pkey");

            entity.ToTable("change_type");

            entity.HasIndex(e => e.AppliedByProposalId, "change_type_applied_by_proposal_id_04b57b05");

            entity.HasIndex(e => e.Key, "change_type_key_eca98835");

            entity.HasIndex(e => e.Key, "change_type_key_eca98835_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "change_type_key_unique").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "change_type_verified_by_agent_id_702d698c");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.ChangeTypes)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("change_type_applied_by_proposal_id_04b57b05_fk_proposal_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.ChangeTypes)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("change_type_verified_by_agent_id_702d698c_fk_agent_id");
        });

        modelBuilder.Entity<ChangeTypeLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("change_type_label_pkey");

            entity.ToTable("change_type_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "change_type_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "change_type_label_vocabulary_id_949164d5");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.ChangeTypeLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("change_type_label_vocabulary_id_949164d5_fk_change_type_id");
        });

        modelBuilder.Entity<CloseReason>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("close_reason_pkey");

            entity.ToTable("close_reason");

            entity.HasIndex(e => e.Key, "close_reason_key_1a452f43");

            entity.HasIndex(e => e.Key, "close_reason_key_1a452f43_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "close_reason_key_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<CloseReasonLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("close_reason_label_pkey");

            entity.ToTable("close_reason_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "close_reason_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "close_reason_label_vocabulary_id_73f075c0");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.CloseReasonLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("close_reason_label_vocabulary_id_73f075c0_fk_close_reason_id");
        });

        modelBuilder.Entity<Comment>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("comment_pkey");

            entity.ToTable("comment");

            entity.HasIndex(e => e.AuthorId, "comment_author_id_36cf9cf3");

            entity.HasIndex(e => new { e.SubjectType, e.SubjectId, e.CreatedAt }, "comment_subject_idx");

            entity.HasIndex(e => e.Id, "comment_tenant_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AuthorId).HasColumnName("author_id");
            entity.Property(e => e.Body).HasColumnName("body");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");
            entity.Property(e => e.EditedAt).HasColumnName("edited_at");
            entity.Property(e => e.SubjectId).HasColumnName("subject_id");
            entity.Property(e => e.SubjectType)
                .HasMaxLength(64)
                .HasColumnName("subject_type");

            entity.HasOne(d => d.Author).WithMany(p => p.Comments)
                .HasForeignKey(d => d.AuthorId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("comment_author_id_36cf9cf3_fk_app_user_id");

            entity.HasOne(d => d.AuthorNavigation).WithMany(p => p.Comments)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.AuthorId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("comment_author_is_member");
        });

        modelBuilder.Entity<CommentMention>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("comment_mention_pkey");

            entity.ToTable("comment_mention");

            entity.HasIndex(e => e.CommentId, "comment_mention_comment_id_34094d5b");

            entity.HasIndex(e => new { e.CommentId, e.UserId }, "comment_mention_unique").IsUnique();

            entity.HasIndex(e => e.UserId, "comment_mention_user_id_3fabeafb");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CommentId).HasColumnName("comment_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.Comment).WithMany(p => p.CommentMentions)
                .HasForeignKey(d => d.CommentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("comment_mention_comment_id_34094d5b_fk_comment_id");

            entity.HasOne(d => d.User).WithMany(p => p.CommentMentions)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("comment_mention_user_id_3fabeafb_fk_app_user_id");

            entity.HasOne(d => d.UserNavigation).WithMany(p => p.CommentMentions)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("comment_mention_user_is_member");
        });

        modelBuilder.Entity<CommentRevision>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("comment_revision_pkey");

            entity.ToTable("comment_revision");

            entity.HasIndex(e => e.CommentId, "comment_revision_comment_id_9ec83f48");

            entity.HasIndex(e => e.EditedById, "comment_revision_edited_by_id_f0ed1048");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Body).HasColumnName("body");
            entity.Property(e => e.CommentId).HasColumnName("comment_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.EditedById).HasColumnName("edited_by_id");

            entity.HasOne(d => d.Comment).WithMany(p => p.CommentRevisions)
                .HasForeignKey(d => d.CommentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("comment_revision_comment_id_9ec83f48_fk_comment_id");

            entity.HasOne(d => d.EditedBy).WithMany(p => p.CommentRevisions)
                .HasForeignKey(d => d.EditedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("comment_revision_edited_by_id_f0ed1048_fk_app_user_id");

            entity.HasOne(d => d.EditedByNavigation).WithMany(p => p.CommentRevisions)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.EditedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("comment_revision_editor_is_member");
        });

        modelBuilder.Entity<ComplianceAssessment>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("compliance_assessment_pkey");

            entity.ToTable("compliance_assessment");

            entity.HasIndex(e => e.AssessedById, "compliance_assessment_assessed_by_id_f16849f9");

            entity.HasIndex(e => e.RiskRatingId, "compliance_assessment_risk_rating_id_6e2708dc");

            entity.HasIndex(e => e.ScopeId, "compliance_assessment_scope_id_db7d2891");

            entity.HasIndex(e => e.StatusId, "compliance_assessment_status_id_a055a68a");

            entity.HasIndex(e => e.TenantObligationId, "compliance_assessment_tenant_obligation_id_11f4c37a");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AssessedAt).HasColumnName("assessed_at");
            entity.Property(e => e.AssessedById).HasColumnName("assessed_by_id");
            entity.Property(e => e.Method)
                .HasMaxLength(24)
                .HasColumnName("method");
            entity.Property(e => e.NextReviewDate).HasColumnName("next_review_date");
            entity.Property(e => e.Rationale).HasColumnName("rationale");
            entity.Property(e => e.RiskRatingId).HasColumnName("risk_rating_id");
            entity.Property(e => e.ScopeId).HasColumnName("scope_id");
            entity.Property(e => e.StatusId).HasColumnName("status_id");
            entity.Property(e => e.TenantObligationId).HasColumnName("tenant_obligation_id");

            entity.HasOne(d => d.AssessedBy).WithMany(p => p.ComplianceAssessments)
                .HasForeignKey(d => d.AssessedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("compliance_assessment_assessed_by_id_f16849f9_fk_app_user_id");

            entity.HasOne(d => d.AssessedByNavigation).WithMany(p => p.ComplianceAssessments)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.AssessedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("compliance_assessment_assessed_by_id_same_tenant");

            entity.HasOne(d => d.RiskRating).WithMany(p => p.ComplianceAssessments)
                .HasForeignKey(d => d.RiskRatingId)
                .HasConstraintName("compliance_assessment_risk_rating_id_6e2708dc_fk_risk_rating_id");

            entity.HasOne(d => d.Scope).WithMany(p => p.ComplianceAssessments)
                .HasForeignKey(d => d.ScopeId)
                .HasConstraintName("compliance_assessmen_scope_id_db7d2891_fk_tenant_ob");

            entity.HasOne(d => d.Status).WithMany(p => p.ComplianceAssessments)
                .HasForeignKey(d => d.StatusId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("compliance_assessmen_status_id_a055a68a_fk_complianc");

            entity.HasOne(d => d.TenantObligation).WithMany(p => p.ComplianceAssessments)
                .HasForeignKey(d => d.TenantObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("compliance_assessmen_tenant_obligation_id_11f4c37a_fk_tenant_ob");
        });

        modelBuilder.Entity<ComplianceStatus>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("compliance_status_pkey");

            entity.ToTable("compliance_status");

            entity.HasIndex(e => e.Key, "compliance_status_key_a427fc73");

            entity.HasIndex(e => e.Key, "compliance_status_key_a427fc73_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "compliance_status_key_unique").IsUnique();

            entity.HasIndex(e => e.Id, "compliance_status_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.Ordinal).HasColumnName("ordinal");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<ComplianceStatusLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("compliance_status_label_pkey");

            entity.ToTable("compliance_status_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "compliance_status_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "compliance_status_label_vocabulary_id_8daadd3d");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.ComplianceStatusLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("compliance_status_la_vocabulary_id_8daadd3d_fk_complianc");
        });

        modelBuilder.Entity<ContentLanguage>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_content_language_pkey");

            entity.ToTable("content_language");

            entity.HasIndex(e => e.LanguageId, "tenant_content_language_language_id_f0844329");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.LanguageId).HasColumnName("language_id");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");

            entity.HasOne(d => d.Language).WithMany(p => p.ContentLanguages)
                .HasForeignKey(d => d.LanguageId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_content_language_language_id_f0844329_fk_language_id");
        });

        modelBuilder.Entity<DismissalReason>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("dismissal_reason_pkey");

            entity.ToTable("dismissal_reason");

            entity.HasIndex(e => e.Key, "dismissal_reason_key_92486a67");

            entity.HasIndex(e => e.Key, "dismissal_reason_key_92486a67_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "dismissal_reason_key_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<DismissalReasonLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("dismissal_reason_label_pkey");

            entity.ToTable("dismissal_reason_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "dismissal_reason_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "dismissal_reason_label_vocabulary_id_04318d3c");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.DismissalReasonLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("dismissal_reason_lab_vocabulary_id_04318d3c_fk_dismissal");
        });

        modelBuilder.Entity<DutyOccurrence>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("duty_occurrence_pkey");

            entity.ToTable("duty_occurrence");

            entity.HasIndex(e => e.CompletedById, "duty_occurrence_completed_by_id_3e9b68e0");

            entity.HasIndex(e => e.OrgUnitId, "duty_occurrence_org_unit_id_91e2f402");

            entity.HasIndex(e => e.OwnerId, "duty_occurrence_owner_id_719301bf");

            entity.HasIndex(e => e.OwnerTeamId, "duty_occurrence_owner_team_id_68c2c448");

            entity.HasIndex(e => e.RecurringDutyId, "duty_occurrence_recurring_duty_id_e1bb3a48");

            entity.HasIndex(e => e.TenantObligationId, "duty_occurrence_tenant_obligation_id_e97165c1");

            entity.HasIndex(e => new { e.RecurringDutyId, e.OrgUnitId, e.DueDate }, "duty_occurrence_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
            entity.Property(e => e.CompletedById).HasColumnName("completed_by_id");
            entity.Property(e => e.DueDate).HasColumnName("due_date");
            entity.Property(e => e.Note).HasColumnName("note");
            entity.Property(e => e.OrgUnitId).HasColumnName("org_unit_id");
            entity.Property(e => e.OwnerId).HasColumnName("owner_id");
            entity.Property(e => e.OwnerTeamId).HasColumnName("owner_team_id");
            entity.Property(e => e.RecurringDutyId).HasColumnName("recurring_duty_id");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.TenantObligationId).HasColumnName("tenant_obligation_id");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.CompletedBy).WithMany(p => p.DutyOccurrenceCompletedBies)
                .HasForeignKey(d => d.CompletedById)
                .HasConstraintName("duty_occurrence_completed_by_id_3e9b68e0_fk_app_user_id");

            entity.HasOne(d => d.CompletedByNavigation).WithMany(p => p.DutyOccurrenceCompletedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.CompletedById)
                .HasConstraintName("duty_occurrence_completed_by_id_same_tenant");

            entity.HasOne(d => d.OrgUnit).WithMany(p => p.DutyOccurrences)
                .HasForeignKey(d => d.OrgUnitId)
                .HasConstraintName("duty_occurrence_org_unit_id_91e2f402_fk_org_unit_id");

            entity.HasOne(d => d.Owner).WithMany(p => p.DutyOccurrenceOwners)
                .HasForeignKey(d => d.OwnerId)
                .HasConstraintName("duty_occurrence_owner_id_719301bf_fk_app_user_id");

            entity.HasOne(d => d.OwnerNavigation).WithMany(p => p.DutyOccurrenceOwnerNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.OwnerId)
                .HasConstraintName("duty_occurrence_owner_id_same_tenant");

            entity.HasOne(d => d.OwnerTeam).WithMany(p => p.DutyOccurrences)
                .HasForeignKey(d => d.OwnerTeamId)
                .HasConstraintName("duty_occurrence_owner_team_id_68c2c448_fk_team_id");

            entity.HasOne(d => d.RecurringDuty).WithMany(p => p.DutyOccurrences)
                .HasForeignKey(d => d.RecurringDutyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("duty_occurrence_recurring_duty_id_e1bb3a48_fk_recurring_duty_id");

            entity.HasOne(d => d.TenantObligation).WithMany(p => p.DutyOccurrences)
                .HasForeignKey(d => d.TenantObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("duty_occurrence_tenant_obligation_id_e97165c1_fk_tenant_ob");
        });

        modelBuilder.Entity<DutyType>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("duty_type_pkey");

            entity.ToTable("duty_type");

            entity.HasIndex(e => e.AppliedByProposalId, "duty_type_applied_by_proposal_id_b7c29917");

            entity.HasIndex(e => e.Key, "duty_type_key_aa691425");

            entity.HasIndex(e => e.Key, "duty_type_key_aa691425_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "duty_type_key_unique").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "duty_type_verified_by_agent_id_431a36b4");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.DutyTypes)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("duty_type_applied_by_proposal_id_b7c29917_fk_proposal_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.DutyTypes)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("duty_type_verified_by_agent_id_431a36b4_fk_agent_id");
        });

        modelBuilder.Entity<DutyTypeLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("duty_type_label_pkey");

            entity.ToTable("duty_type_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "duty_type_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "duty_type_label_vocabulary_id_6439ba70");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.DutyTypeLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("duty_type_label_vocabulary_id_6439ba70_fk_duty_type_id");
        });

        modelBuilder.Entity<EffortSize>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("effort_size_pkey");

            entity.ToTable("effort_size");

            entity.HasIndex(e => e.Key, "effort_size_key_f746bdaf");

            entity.HasIndex(e => e.Key, "effort_size_key_f746bdaf_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "effort_size_key_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<EffortSizeLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("effort_size_label_pkey");

            entity.ToTable("effort_size_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "effort_size_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "effort_size_label_vocabulary_id_508e623b");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.EffortSizeLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("effort_size_label_vocabulary_id_508e623b_fk_effort_size_id");
        });

        modelBuilder.Entity<EmailMessage>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("email_message_pkey");

            entity.ToTable("email_message");

            entity.HasIndex(e => new { e.UserId, e.Template, e.SubjectType, e.SubjectId, e.SentOn }, "email_message_once_a_day").IsUnique();

            entity.HasIndex(e => e.UserId, "email_message_user_id_c0129e0a");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Error).HasColumnName("error");
            entity.Property(e => e.ProviderMessageId)
                .HasMaxLength(255)
                .HasColumnName("provider_message_id");
            entity.Property(e => e.QueuedAt).HasColumnName("queued_at");
            entity.Property(e => e.SentAt).HasColumnName("sent_at");
            entity.Property(e => e.SentOn).HasColumnName("sent_on");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.Subject).HasColumnName("subject");
            entity.Property(e => e.SubjectId).HasColumnName("subject_id");
            entity.Property(e => e.SubjectType)
                .HasMaxLength(64)
                .HasColumnName("subject_type");
            entity.Property(e => e.Template)
                .HasMaxLength(64)
                .HasColumnName("template");
            entity.Property(e => e.ToEmail)
                .HasColumnType("citext")
                .HasColumnName("to_email");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.User).WithMany(p => p.EmailMessages)
                .HasForeignKey(d => d.UserId)
                .HasConstraintName("email_message_user_id_c0129e0a_fk_app_user_id");

            entity.HasOne(d => d.UserNavigation).WithMany(p => p.EmailMessages)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.UserId)
                .HasConstraintName("email_message_user_is_member");
        });

        modelBuilder.Entity<EntityScopeExclusion>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("entity_scope_exclusion_pkey");

            entity.ToTable("entity_scope_exclusion");

            entity.HasIndex(e => e.AddedById, "entity_scope_exclusion_added_by_id_df3f4a18");

            entity.HasIndex(e => e.OrgUnitId, "entity_scope_exclusion_org_unit_id_316367fe");

            entity.HasIndex(e => e.RequestId, "entity_scope_exclusion_request_id_a3ff5d01");

            entity.HasIndex(e => e.TermId, "entity_scope_exclusion_term_id_0cc7c54e");

            entity.HasIndex(e => new { e.OrgUnitId, e.TermId }, "entity_scope_exclusion_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AddedAt).HasColumnName("added_at");
            entity.Property(e => e.AddedById).HasColumnName("added_by_id");
            entity.Property(e => e.OrgUnitId).HasColumnName("org_unit_id");
            entity.Property(e => e.RequestId).HasColumnName("request_id");
            entity.Property(e => e.TermId).HasColumnName("term_id");

            entity.HasOne(d => d.AddedBy).WithMany(p => p.EntityScopeExclusions)
                .HasForeignKey(d => d.AddedById)
                .HasConstraintName("entity_scope_exclusion_added_by_id_df3f4a18_fk_app_user_id");

            entity.HasOne(d => d.OrgUnit).WithMany(p => p.EntityScopeExclusions)
                .HasForeignKey(d => d.OrgUnitId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("entity_scope_exclusion_org_unit_id_316367fe_fk_org_unit_id");

            entity.HasOne(d => d.Request).WithMany(p => p.EntityScopeExclusions)
                .HasForeignKey(d => d.RequestId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("entity_scope_exclusi_request_id_a3ff5d01_fk_footprint");

            entity.HasOne(d => d.Term).WithMany(p => p.EntityScopeExclusions)
                .HasForeignKey(d => d.TermId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("entity_scope_exclusion_term_id_0cc7c54e_fk_taxonomy_term_id");
        });

        modelBuilder.Entity<EvalQuestion>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("eval_question_pkey");

            entity.ToTable("eval_question");

            entity.HasIndex(e => e.Key, "eval_question_key_e40eeeb2_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "eval_question_key_key").IsUnique();

            entity.HasIndex(e => e.Lang, "eval_question_lang_00009b44");

            entity.HasIndex(e => e.Lang, "eval_question_lang_00009b44_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AsOf).HasColumnName("as_of");
            entity.Property(e => e.Expected)
                .HasColumnType("character varying(200)[]")
                .HasColumnName("expected");
            entity.Property(e => e.Key)
                .HasMaxLength(40)
                .HasColumnName("key");
            entity.Property(e => e.Lang)
                .HasMaxLength(8)
                .HasColumnName("lang");
            entity.Property(e => e.MatchKind)
                .HasMaxLength(10)
                .HasColumnName("match_kind");
            entity.Property(e => e.Notes).HasColumnName("notes");
            entity.Property(e => e.Question).HasColumnName("question");
            entity.Property(e => e.Via)
                .HasMaxLength(6)
                .HasColumnName("via");

            entity.HasOne(d => d.LangNavigation).WithMany(p => p.EvalQuestions)
                .HasPrincipalKey(p => p.Key)
                .HasForeignKey(d => d.Lang)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("eval_question_lang_00009b44_fk_language_key");
        });

        modelBuilder.Entity<EvalRun>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("eval_run_pkey");

            entity.ToTable("eval_run");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Config)
                .HasColumnType("jsonb")
                .HasColumnName("config");
            entity.Property(e => e.Metrics)
                .HasColumnType("jsonb")
                .HasColumnName("metrics");
            entity.Property(e => e.Results)
                .HasColumnType("jsonb")
                .HasColumnName("results");
            entity.Property(e => e.RunAt).HasColumnName("run_at");
        });

        modelBuilder.Entity<Evidence>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("evidence_pkey");

            entity.ToTable("evidence");

            entity.HasIndex(e => e.CaseId, "evidence_case_id_8efce6ad");

            entity.HasIndex(e => e.UploadedById, "evidence_uploaded_by_id_8bc2af6e");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CaseId).HasColumnName("case_id");
            entity.Property(e => e.ContentHash)
                .HasMaxLength(128)
                .HasColumnName("content_hash");
            entity.Property(e => e.Kind)
                .HasMaxLength(16)
                .HasColumnName("kind");
            entity.Property(e => e.MimeType)
                .HasMaxLength(255)
                .HasColumnName("mime_type");
            entity.Property(e => e.Name).HasColumnName("name");
            entity.Property(e => e.RemovedAt).HasColumnName("removed_at");
            entity.Property(e => e.ScanState)
                .HasMaxLength(16)
                .HasColumnName("scan_state");
            entity.Property(e => e.ScannedAt).HasColumnName("scanned_at");
            entity.Property(e => e.SizeBytes).HasColumnName("size_bytes");
            entity.Property(e => e.StorageKey).HasColumnName("storage_key");
            entity.Property(e => e.UploadedAt).HasColumnName("uploaded_at");
            entity.Property(e => e.UploadedById).HasColumnName("uploaded_by_id");
            entity.Property(e => e.Url).HasColumnName("url");

            entity.HasOne(d => d.Case).WithMany(p => p.Evidences)
                .HasForeignKey(d => d.CaseId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("evidence_case_id_8efce6ad_fk_change_case_id");

            entity.HasOne(d => d.UploadedBy).WithMany(p => p.Evidences)
                .HasForeignKey(d => d.UploadedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("evidence_uploaded_by_id_8bc2af6e_fk_app_user_id");

            entity.HasOne(d => d.UploadedByNavigation).WithMany(p => p.Evidences)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.UploadedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("evidence_uploaded_by_id_same_tenant");
        });

        modelBuilder.Entity<ExportJob>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("export_job_pkey");

            entity.ToTable("export_job");

            entity.HasIndex(e => e.RequestedById, "export_job_requested_by_id_49e47d29");

            entity.HasIndex(e => e.CreatedAt, "export_job_tenant_newest_idx").IsDescending();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
            entity.Property(e => e.ContentHash)
                .HasMaxLength(64)
                .HasColumnName("content_hash");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.DownloadedAt).HasColumnName("downloaded_at");
            entity.Property(e => e.Error).HasColumnName("error");
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            entity.Property(e => e.Filters)
                .HasColumnType("jsonb")
                .HasColumnName("filters");
            entity.Property(e => e.Format)
                .HasMaxLength(8)
                .HasColumnName("format");
            entity.Property(e => e.Kind)
                .HasMaxLength(32)
                .HasColumnName("kind");
            entity.Property(e => e.RequestedById).HasColumnName("requested_by_id");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.StorageKey)
                .HasMaxLength(255)
                .HasColumnName("storage_key");
            entity.Property(e => e.SubjectId).HasColumnName("subject_id");

            entity.HasOne(d => d.RequestedBy).WithMany(p => p.ExportJobs)
                .HasForeignKey(d => d.RequestedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("export_job_requested_by_id_49e47d29_fk_app_user_id");
        });

        modelBuilder.Entity<Feedback>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("feedback_pkey");

            entity.ToTable("feedback");

            entity.HasIndex(e => new { e.CreatedById, e.CreatedAt }, "feedback_created_by_idx").IsDescending(false, true);

            entity.HasIndex(e => e.Number, "feedback_number_key").IsUnique();

            entity.HasIndex(e => new { e.StatusId, e.CreatedAt }, "feedback_status_idx").IsDescending(false, true);

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AppVersion)
                .HasMaxLength(64)
                .HasDefaultValueSql("''::character varying")
                .HasColumnName("app_version");
            entity.Property(e => e.CategoryId).HasColumnName("category_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.CreatedById).HasColumnName("created_by_id");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.Number)
                .ValueGeneratedOnAdd()
                .UseIdentityAlwaysColumn()
                .HasColumnName("number");
            entity.Property(e => e.PagePath)
                .HasMaxLength(500)
                .HasDefaultValueSql("''::character varying")
                .HasColumnName("page_path");
            entity.Property(e => e.RespondedAt).HasColumnName("responded_at");
            entity.Property(e => e.RespondedById).HasColumnName("responded_by_id");
            entity.Property(e => e.Response)
                .HasDefaultValueSql("''::text")
                .HasColumnName("response");
            entity.Property(e => e.StatusId).HasColumnName("status_id");
            entity.Property(e => e.Title)
                .HasMaxLength(200)
                .HasColumnName("title");
            entity.Property(e => e.UserAgent)
                .HasMaxLength(400)
                .HasDefaultValueSql("''::character varying")
                .HasColumnName("user_agent");
            entity.Property(e => e.Version)
                .HasDefaultValue(1)
                .HasColumnName("version");

            entity.HasOne(d => d.Category).WithMany(p => p.Feedbacks)
                .HasForeignKey(d => d.CategoryId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("feedback_category_id_fkey");

            entity.HasOne(d => d.CreatedBy).WithMany(p => p.FeedbackCreatedBies)
                .HasForeignKey(d => d.CreatedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("feedback_created_by_id_fkey");

            entity.HasOne(d => d.RespondedBy).WithMany(p => p.FeedbackRespondedBies)
                .HasForeignKey(d => d.RespondedById)
                .HasConstraintName("feedback_responded_by_id_fkey");

            entity.HasOne(d => d.Status).WithMany(p => p.Feedbacks)
                .HasForeignKey(d => d.StatusId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("feedback_status_id_fkey");
        });

        modelBuilder.Entity<FeedbackCategory>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("feedback_category_pkey");

            entity.ToTable("feedback_category");

            entity.HasIndex(e => e.Id, "feedback_category_id_idx").IsUnique();

            entity.HasIndex(e => e.Key, "feedback_category_key_idx");

            entity.HasIndex(e => e.Key, "feedback_category_key_idx1").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "feedback_category_key_key").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<FeedbackCategoryLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("feedback_category_label_pkey");

            entity.ToTable("feedback_category_label");

            entity.HasIndex(e => e.VocabularyId, "feedback_category_label_vocabulary_id_idx");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "feedback_category_label_vocabulary_id_language_key").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.FeedbackCategoryLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("feedback_category_label_vocabulary_fk");
        });

        modelBuilder.Entity<FeedbackStatus>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("feedback_status_pkey");

            entity.ToTable("feedback_status");

            entity.HasIndex(e => e.Id, "feedback_status_id_idx").IsUnique();

            entity.HasIndex(e => e.Key, "feedback_status_key_idx");

            entity.HasIndex(e => e.Key, "feedback_status_key_idx1").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "feedback_status_key_key").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<FeedbackStatusLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("feedback_status_label_pkey");

            entity.ToTable("feedback_status_label");

            entity.HasIndex(e => e.VocabularyId, "feedback_status_label_vocabulary_id_idx");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "feedback_status_label_vocabulary_id_language_key").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.FeedbackStatusLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("feedback_status_label_vocabulary_fk");
        });

        modelBuilder.Entity<Flag>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("flag_pkey");

            entity.ToTable("flag");

            entity.HasIndex(e => e.AppliedByProposalId, "flag_applied_by_proposal_id_a3ac9e46");

            entity.HasIndex(e => e.Key, "flag_key_7367111c");

            entity.HasIndex(e => e.Key, "flag_key_7367111c_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "flag_key_unique").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "flag_verified_by_agent_id_12f5db62");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.Flags)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("flag_applied_by_proposal_id_a3ac9e46_fk_proposal_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.Flags)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("flag_verified_by_agent_id_12f5db62_fk_agent_id");
        });

        modelBuilder.Entity<FlagLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("flag_label_pkey");

            entity.ToTable("flag_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "flag_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "flag_label_vocabulary_id_14668dc7");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.FlagLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("flag_label_vocabulary_id_14668dc7_fk_flag_id");
        });

        modelBuilder.Entity<FootprintChangeAdd>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("footprint_change_add_pkey");

            entity.ToTable("footprint_change_add");

            entity.HasIndex(e => e.RequestId, "footprint_change_add_request_id_09da2171");

            entity.HasIndex(e => e.TermId, "footprint_change_add_term_id_f3c4518f");

            entity.HasIndex(e => new { e.RequestId, e.TermId }, "footprint_change_add_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.RequestId).HasColumnName("request_id");
            entity.Property(e => e.TermId).HasColumnName("term_id");

            entity.HasOne(d => d.Request).WithMany(p => p.FootprintChangeAdds)
                .HasForeignKey(d => d.RequestId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("footprint_change_add_request_id_09da2171_fk_footprint");

            entity.HasOne(d => d.Term).WithMany(p => p.FootprintChangeAdds)
                .HasForeignKey(d => d.TermId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("footprint_change_add_term_id_f3c4518f_fk_taxonomy_term_id");
        });

        modelBuilder.Entity<FootprintChangeEntityTerm>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("footprint_change_entity_term_pkey");

            entity.ToTable("footprint_change_entity_term");

            entity.HasIndex(e => e.OrgUnitId, "footprint_change_entity_term_org_unit_id_923037f6");

            entity.HasIndex(e => e.RequestId, "footprint_change_entity_term_request_id_e434e014");

            entity.HasIndex(e => e.TermId, "footprint_change_entity_term_term_id_2c917d2a");

            entity.HasIndex(e => new { e.RequestId, e.OrgUnitId, e.TermId }, "footprint_change_entity_term_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Action)
                .HasMaxLength(16)
                .HasColumnName("action");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.OrgUnitId).HasColumnName("org_unit_id");
            entity.Property(e => e.RequestId).HasColumnName("request_id");
            entity.Property(e => e.TermId).HasColumnName("term_id");

            entity.HasOne(d => d.OrgUnit).WithMany(p => p.FootprintChangeEntityTerms)
                .HasForeignKey(d => d.OrgUnitId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("footprint_change_ent_org_unit_id_923037f6_fk_org_unit_");

            entity.HasOne(d => d.Request).WithMany(p => p.FootprintChangeEntityTerms)
                .HasForeignKey(d => d.RequestId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("footprint_change_ent_request_id_e434e014_fk_footprint");

            entity.HasOne(d => d.Term).WithMany(p => p.FootprintChangeEntityTerms)
                .HasForeignKey(d => d.TermId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("footprint_change_ent_term_id_2c917d2a_fk_taxonomy_");
        });

        modelBuilder.Entity<FootprintChangeRemove>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("footprint_change_remove_pkey");

            entity.ToTable("footprint_change_remove");

            entity.HasIndex(e => e.RequestId, "footprint_change_remove_request_id_711baecd");

            entity.HasIndex(e => e.TermId, "footprint_change_remove_term_id_d6d86b3e");

            entity.HasIndex(e => new { e.RequestId, e.TermId }, "footprint_change_remove_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.RequestId).HasColumnName("request_id");
            entity.Property(e => e.TermId).HasColumnName("term_id");

            entity.HasOne(d => d.Request).WithMany(p => p.FootprintChangeRemoves)
                .HasForeignKey(d => d.RequestId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("footprint_change_rem_request_id_711baecd_fk_footprint");

            entity.HasOne(d => d.Term).WithMany(p => p.FootprintChangeRemoves)
                .HasForeignKey(d => d.TermId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("footprint_change_remove_term_id_d6d86b3e_fk_taxonomy_term_id");
        });

        modelBuilder.Entity<FootprintChangeRequest>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("footprint_change_request_pkey");

            entity.ToTable("footprint_change_request");

            entity.HasIndex(e => e.DecidedById, "footprint_change_request_decided_by_id_c0eb7c4a");

            entity.HasIndex(e => e.RequestedById, "footprint_change_request_requested_by_id_ac8062bc");

            entity.HasIndex(e => e.Id, "footprint_change_request_tenant_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.DecidedAt).HasColumnName("decided_at");
            entity.Property(e => e.DecidedById).HasColumnName("decided_by_id");
            entity.Property(e => e.DecisionNote).HasColumnName("decision_note");
            entity.Property(e => e.Preview)
                .HasColumnType("jsonb")
                .HasColumnName("preview");
            entity.Property(e => e.RequestedAt).HasColumnName("requested_at");
            entity.Property(e => e.RequestedById).HasColumnName("requested_by_id");
            entity.Property(e => e.RequesterSoleApprover).HasColumnName("requester_sole_approver");
            entity.Property(e => e.SoleApprover).HasColumnName("sole_approver");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.DecidedBy).WithMany(p => p.FootprintChangeRequestDecidedBies)
                .HasForeignKey(d => d.DecidedById)
                .HasConstraintName("footprint_change_request_decided_by_id_c0eb7c4a_fk_app_user_id");

            entity.HasOne(d => d.RequestedBy).WithMany(p => p.FootprintChangeRequestRequestedBies)
                .HasForeignKey(d => d.RequestedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("footprint_change_req_requested_by_id_ac8062bc_fk_app_user_");
        });

        modelBuilder.Entity<FootprintChangeScopeItem>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("footprint_change_scope_item_pkey");

            entity.ToTable("footprint_change_scope_item");

            entity.HasIndex(e => e.RequestId, "footprint_change_scope_item_request_id_87435d0d");

            entity.HasIndex(e => e.ScopeItemId, "footprint_change_scope_item_scope_item_id_1a413198");

            entity.HasIndex(e => new { e.RequestId, e.ScopeItemId }, "footprint_change_scope_item_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Action)
                .HasMaxLength(16)
                .HasColumnName("action");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.RequestId).HasColumnName("request_id");
            entity.Property(e => e.ScopeItemId).HasColumnName("scope_item_id");

            entity.HasOne(d => d.Request).WithMany(p => p.FootprintChangeScopeItems)
                .HasForeignKey(d => d.RequestId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("footprint_change_sco_request_id_87435d0d_fk_footprint");

            entity.HasOne(d => d.ScopeItem).WithMany(p => p.FootprintChangeScopeItems)
                .HasForeignKey(d => d.ScopeItemId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("footprint_change_sco_scope_item_id_1a413198_fk_scope_ite");
        });

        modelBuilder.Entity<FootprintHistory>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("footprint_history_pkey");

            entity.ToTable("footprint_history");

            entity.HasIndex(e => e.ChangedById, "footprint_history_changed_by_id_ba7e9043");

            entity.HasIndex(e => e.OrgUnitId, "footprint_history_org_unit_id_5a804779");

            entity.HasIndex(e => e.RequestId, "footprint_history_request_id_27b0829b");

            entity.HasIndex(e => e.ScopeItemId, "footprint_history_scope_item_id_e63c3d37");

            entity.HasIndex(e => e.ChangedAt, "footprint_history_tenant_time");

            entity.HasIndex(e => e.TermId, "footprint_history_term_id_dbc5a7bb");

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.Action)
                .HasMaxLength(16)
                .HasColumnName("action");
            entity.Property(e => e.ChangedAt).HasColumnName("changed_at");
            entity.Property(e => e.ChangedById).HasColumnName("changed_by_id");
            entity.Property(e => e.OrgUnitId).HasColumnName("org_unit_id");
            entity.Property(e => e.Reason).HasColumnName("reason");
            entity.Property(e => e.RequestId).HasColumnName("request_id");
            entity.Property(e => e.ScopeItemId).HasColumnName("scope_item_id");
            entity.Property(e => e.StepUpEventId).HasColumnName("step_up_event_id");
            entity.Property(e => e.TermId).HasColumnName("term_id");

            entity.HasOne(d => d.ChangedBy).WithMany(p => p.FootprintHistories)
                .HasForeignKey(d => d.ChangedById)
                .HasConstraintName("footprint_history_changed_by_id_ba7e9043_fk_app_user_id");

            entity.HasOne(d => d.OrgUnit).WithMany(p => p.FootprintHistories)
                .HasForeignKey(d => d.OrgUnitId)
                .HasConstraintName("footprint_history_org_unit_id_5a804779_fk_org_unit_id");

            entity.HasOne(d => d.Request).WithMany(p => p.FootprintHistories)
                .HasForeignKey(d => d.RequestId)
                .HasConstraintName("footprint_history_request_id_27b0829b_fk_footprint");

            entity.HasOne(d => d.ScopeItem).WithMany(p => p.FootprintHistories)
                .HasForeignKey(d => d.ScopeItemId)
                .HasConstraintName("footprint_history_scope_item_id_e63c3d37_fk_scope_item_id");

            entity.HasOne(d => d.Term).WithMany(p => p.FootprintHistories)
                .HasForeignKey(d => d.TermId)
                .HasConstraintName("footprint_history_term_id_dbc5a7bb_fk_taxonomy_term_id");
        });

        modelBuilder.Entity<FootprintTerm>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("footprint_term_pkey");

            entity.ToTable("footprint_term");

            entity.HasIndex(e => e.AddedById, "footprint_term_added_by_id_80905cd9");

            entity.HasIndex(e => e.TermId, "footprint_term_term_id_42575ac0");

            entity.HasIndex(e => e.TermId, "footprint_term_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AddedAt).HasColumnName("added_at");
            entity.Property(e => e.AddedById).HasColumnName("added_by_id");
            entity.Property(e => e.TermId).HasColumnName("term_id");

            entity.HasOne(d => d.AddedBy).WithMany(p => p.FootprintTerms)
                .HasForeignKey(d => d.AddedById)
                .HasConstraintName("footprint_term_added_by_id_80905cd9_fk_app_user_id");

            entity.HasOne(d => d.Term).WithOne(p => p.FootprintTerm)
                .HasForeignKey<FootprintTerm>(d => d.TermId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("footprint_term_term_id_42575ac0_fk_taxonomy_term_id");
        });

        modelBuilder.Entity<Gap>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("gap_pkey");

            entity.ToTable("gap");

            entity.HasIndex(e => e.AcceptanceReasonId, "gap_acceptance_reason_id_d561c331");

            entity.HasIndex(e => e.AcceptanceRequestedById, "gap_acceptance_requested_by_id_2856faeb");

            entity.HasIndex(e => e.AcceptedById, "gap_accepted_by_id_752db397");

            entity.HasIndex(e => e.ClosedById, "gap_closed_by_id_d09694fc");

            entity.HasIndex(e => e.IdentifiedById, "gap_identified_by_id_068ba155");

            entity.HasIndex(e => e.OrgUnitId, "gap_org_unit_id_d8766458");

            entity.HasIndex(e => e.OwnerId, "gap_owner_id_f65089d9");

            entity.HasIndex(e => e.OwnerTeamId, "gap_owner_team_id_42124fc2");

            entity.HasIndex(e => e.SeverityId, "gap_severity_id_792f7979");

            entity.HasIndex(e => e.SourceId, "gap_source_id_9525dc1d");

            entity.HasIndex(e => e.StatusId, "gap_status_id_a93652a5");

            entity.HasIndex(e => e.TenantObligationId, "gap_tenant_obligation_id_93bc6409");

            entity.HasIndex(e => e.UnitId, "gap_unit_id_a72db0a4");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AcceptanceNote).HasColumnName("acceptance_note");
            entity.Property(e => e.AcceptanceReasonId).HasColumnName("acceptance_reason_id");
            entity.Property(e => e.AcceptanceRequestedAt).HasColumnName("acceptance_requested_at");
            entity.Property(e => e.AcceptanceRequestedById).HasColumnName("acceptance_requested_by_id");
            entity.Property(e => e.AcceptedAt).HasColumnName("accepted_at");
            entity.Property(e => e.AcceptedById).HasColumnName("accepted_by_id");
            entity.Property(e => e.ClosedAt).HasColumnName("closed_at");
            entity.Property(e => e.ClosedById).HasColumnName("closed_by_id");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.IdentifiedAt).HasColumnName("identified_at");
            entity.Property(e => e.IdentifiedById).HasColumnName("identified_by_id");
            entity.Property(e => e.OrgUnitId).HasColumnName("org_unit_id");
            entity.Property(e => e.OwnerId).HasColumnName("owner_id");
            entity.Property(e => e.OwnerTeamId).HasColumnName("owner_team_id");
            entity.Property(e => e.Remediation).HasColumnName("remediation");
            entity.Property(e => e.SeverityId).HasColumnName("severity_id");
            entity.Property(e => e.SourceId).HasColumnName("source_id");
            entity.Property(e => e.StatusId).HasColumnName("status_id");
            entity.Property(e => e.TargetDate).HasColumnName("target_date");
            entity.Property(e => e.TenantObligationId).HasColumnName("tenant_obligation_id");
            entity.Property(e => e.Title)
                .HasMaxLength(200)
                .HasColumnName("title");
            entity.Property(e => e.UnitId).HasColumnName("unit_id");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AcceptanceReason).WithMany(p => p.Gaps)
                .HasForeignKey(d => d.AcceptanceReasonId)
                .HasConstraintName("gap_acceptance_reason_id_d561c331_fk_risk_acceptance_reason_id");

            entity.HasOne(d => d.AcceptanceRequestedBy).WithMany(p => p.GapAcceptanceRequestedBies)
                .HasForeignKey(d => d.AcceptanceRequestedById)
                .HasConstraintName("gap_acceptance_requested_by_id_2856faeb_fk_app_user_id");

            entity.HasOne(d => d.AcceptanceRequestedByNavigation).WithMany(p => p.GapAcceptanceRequestedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.AcceptanceRequestedById)
                .HasConstraintName("gap_acceptance_requested_by_id_same_tenant");

            entity.HasOne(d => d.AcceptedBy).WithMany(p => p.GapAcceptedBies)
                .HasForeignKey(d => d.AcceptedById)
                .HasConstraintName("gap_accepted_by_id_752db397_fk_app_user_id");

            entity.HasOne(d => d.AcceptedByNavigation).WithMany(p => p.GapAcceptedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.AcceptedById)
                .HasConstraintName("gap_accepted_by_id_same_tenant");

            entity.HasOne(d => d.ClosedBy).WithMany(p => p.GapClosedBies)
                .HasForeignKey(d => d.ClosedById)
                .HasConstraintName("gap_closed_by_id_d09694fc_fk_app_user_id");

            entity.HasOne(d => d.ClosedByNavigation).WithMany(p => p.GapClosedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.ClosedById)
                .HasConstraintName("gap_closed_by_id_same_tenant");

            entity.HasOne(d => d.IdentifiedBy).WithMany(p => p.GapIdentifiedBies)
                .HasForeignKey(d => d.IdentifiedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("gap_identified_by_id_068ba155_fk_app_user_id");

            entity.HasOne(d => d.IdentifiedByNavigation).WithMany(p => p.GapIdentifiedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.IdentifiedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("gap_identified_by_id_same_tenant");

            entity.HasOne(d => d.OrgUnit).WithMany(p => p.Gaps)
                .HasForeignKey(d => d.OrgUnitId)
                .HasConstraintName("gap_org_unit_id_d8766458_fk_org_unit_id");

            entity.HasOne(d => d.Owner).WithMany(p => p.GapOwners)
                .HasForeignKey(d => d.OwnerId)
                .HasConstraintName("gap_owner_id_f65089d9_fk_app_user_id");

            entity.HasOne(d => d.OwnerNavigation).WithMany(p => p.GapOwnerNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.OwnerId)
                .HasConstraintName("gap_owner_id_same_tenant");

            entity.HasOne(d => d.OwnerTeam).WithMany(p => p.Gaps)
                .HasForeignKey(d => d.OwnerTeamId)
                .HasConstraintName("gap_owner_team_id_42124fc2_fk_team_id");

            entity.HasOne(d => d.Severity).WithMany(p => p.Gaps)
                .HasForeignKey(d => d.SeverityId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("gap_severity_id_792f7979_fk_risk_rating_id");

            entity.HasOne(d => d.Source).WithMany(p => p.Gaps)
                .HasForeignKey(d => d.SourceId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("gap_source_id_9525dc1d_fk_gap_source_id");

            entity.HasOne(d => d.Status).WithMany(p => p.Gaps)
                .HasForeignKey(d => d.StatusId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("gap_status_id_a93652a5_fk_gap_status_id");

            entity.HasOne(d => d.TenantObligation).WithMany(p => p.Gaps)
                .HasForeignKey(d => d.TenantObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("gap_tenant_obligation_id_93bc6409_fk_tenant_obligation_id");

            entity.HasOne(d => d.Unit).WithMany(p => p.Gaps)
                .HasForeignKey(d => d.UnitId)
                .HasConstraintName("gap_unit_id_a72db0a4_fk_soa_unit_id");
        });

        modelBuilder.Entity<GapSource>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("gap_source_pkey");

            entity.ToTable("gap_source");

            entity.HasIndex(e => e.Key, "gap_source_key_20e2f6b5");

            entity.HasIndex(e => e.Key, "gap_source_key_20e2f6b5_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "gap_source_key_unique").IsUnique();

            entity.HasIndex(e => e.Id, "gap_source_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<GapSourceLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("gap_source_label_pkey");

            entity.ToTable("gap_source_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "gap_source_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "gap_source_label_vocabulary_id_2dbcca75");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.GapSourceLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("gap_source_label_vocabulary_id_2dbcca75_fk_gap_source_id");
        });

        modelBuilder.Entity<GapStatus>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("gap_status_pkey");

            entity.ToTable("gap_status");

            entity.HasIndex(e => e.Key, "gap_status_key_f29a1135");

            entity.HasIndex(e => e.Key, "gap_status_key_f29a1135_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "gap_status_key_unique").IsUnique();

            entity.HasIndex(e => e.Id, "gap_status_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<GapStatusLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("gap_status_label_pkey");

            entity.ToTable("gap_status_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "gap_status_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "gap_status_label_vocabulary_id_c2b90415");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.GapStatusLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("gap_status_label_vocabulary_id_c2b90415_fk_gap_status_id");
        });

        modelBuilder.Entity<ImpactAssessment>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("impact_assessment_pkey");

            entity.ToTable("impact_assessment");

            entity.HasIndex(e => e.CaseId, "impact_assessment_case_id_key").IsUnique();

            entity.HasIndex(e => e.EffortId, "impact_assessment_effort_id_99dc19f8");

            entity.HasIndex(e => e.SavedById, "impact_assessment_saved_by_id_5b660fdd");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Applies)
                .HasMaxLength(16)
                .HasColumnName("applies");
            entity.Property(e => e.CaseId).HasColumnName("case_id");
            entity.Property(e => e.EffortId).HasColumnName("effort_id");
            entity.Property(e => e.InternalDeadline).HasColumnName("internal_deadline");
            entity.Property(e => e.Saved).HasColumnName("saved");
            entity.Property(e => e.SavedAt).HasColumnName("saved_at");
            entity.Property(e => e.SavedById).HasColumnName("saved_by_id");
            entity.Property(e => e.Version).HasColumnName("version");
            entity.Property(e => e.WhatMustChange).HasColumnName("what_must_change");
            entity.Property(e => e.Why).HasColumnName("why");

            entity.HasOne(d => d.Case).WithOne(p => p.ImpactAssessment)
                .HasForeignKey<ImpactAssessment>(d => d.CaseId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("impact_assessment_case_id_97da53a3_fk_change_case_id");

            entity.HasOne(d => d.Effort).WithMany(p => p.ImpactAssessments)
                .HasForeignKey(d => d.EffortId)
                .HasConstraintName("impact_assessment_effort_id_99dc19f8_fk_effort_size_id");

            entity.HasOne(d => d.SavedBy).WithMany(p => p.ImpactAssessments)
                .HasForeignKey(d => d.SavedById)
                .HasConstraintName("impact_assessment_saved_by_id_5b660fdd_fk_app_user_id");

            entity.HasOne(d => d.SavedByNavigation).WithMany(p => p.ImpactAssessments)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.SavedById)
                .HasConstraintName("impact_assessment_saved_by_id_same_tenant");
        });

        modelBuilder.Entity<Instrument>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("instrument_pkey");

            entity.ToTable("instrument");

            entity.HasIndex(e => e.AuthorityId, "instrument_authority_id_9d5880bf");

            entity.HasIndex(e => e.JurisdictionId, "instrument_jurisdiction_id_1e012fd4");

            entity.HasIndex(e => e.LevelId, "instrument_level_id_3749959a");

            entity.HasIndex(e => e.OfficialRef, "instrument_official_ref_trgm")
                .HasMethod("gin")
                .HasOperators(new[] { "gin_trgm_ops" });

            entity.HasIndex(e => e.RegimeId, "instrument_regime_id_b358fffa");

            entity.HasIndex(e => e.StableKey, "instrument_stable_key_5da0db97_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.StableKey, "instrument_stable_key_key").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "instrument_verified_by_agent_id_6da877c8");

            entity.HasIndex(e => e.VerifiedById, "instrument_verified_by_id_fe7d89c4");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AuthorityId).HasColumnName("authority_id");
            entity.Property(e => e.Binding).HasColumnName("binding");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.CreatedByAgentRun).HasColumnName("created_by_agent_run");
            entity.Property(e => e.CreatedOrigin)
                .HasMaxLength(16)
                .HasColumnName("created_origin");
            entity.Property(e => e.EliUri)
                .HasMaxLength(2000)
                .HasColumnName("eli_uri");
            entity.Property(e => e.ImplementsNote).HasColumnName("implements_note");
            entity.Property(e => e.InForceFrom).HasColumnName("in_force_from");
            entity.Property(e => e.InForceFromPrecision)
                .HasMaxLength(8)
                .HasColumnName("in_force_from_precision");
            entity.Property(e => e.InForceTo).HasColumnName("in_force_to");
            entity.Property(e => e.InForceToPrecision)
                .HasMaxLength(8)
                .HasColumnName("in_force_to_precision");
            entity.Property(e => e.JurisdictionId).HasColumnName("jurisdiction_id");
            entity.Property(e => e.LastVerifiedAt).HasColumnName("last_verified_at");
            entity.Property(e => e.LevelId).HasColumnName("level_id");
            entity.Property(e => e.OfficialRef)
                .HasMaxLength(200)
                .HasColumnName("official_ref");
            entity.Property(e => e.Private).HasColumnName("private");
            entity.Property(e => e.RegimeId).HasColumnName("regime_id");
            entity.Property(e => e.ShortName)
                .HasMaxLength(120)
                .HasColumnName("short_name");
            entity.Property(e => e.SourceUrl)
                .HasMaxLength(2000)
                .HasColumnName("source_url");
            entity.Property(e => e.StableKey)
                .HasMaxLength(120)
                .HasColumnName("stable_key");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedById).HasColumnName("verified_by_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");

            entity.HasOne(d => d.Authority).WithMany(p => p.Instruments)
                .HasForeignKey(d => d.AuthorityId)
                .HasConstraintName("instrument_authority_id_9d5880bf_fk_authority_id");

            entity.HasOne(d => d.Jurisdiction).WithMany(p => p.Instruments)
                .HasForeignKey(d => d.JurisdictionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instrument_jurisdiction_id_1e012fd4_fk_jurisdiction_id");

            entity.HasOne(d => d.Level).WithMany(p => p.Instruments)
                .HasForeignKey(d => d.LevelId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instrument_level_id_3749959a_fk_instrument_level_id");

            entity.HasOne(d => d.Regime).WithMany(p => p.Instruments)
                .HasForeignKey(d => d.RegimeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instrument_regime_id_b358fffa_fk_taxonomy_term_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.Instruments)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("instrument_verified_by_agent_id_6da877c8_fk_agent_id");

            entity.HasOne(d => d.VerifiedBy).WithMany(p => p.Instruments)
                .HasForeignKey(d => d.VerifiedById)
                .HasConstraintName("instrument_verified_by_id_fe7d89c4_fk_app_user_id");
        });

        modelBuilder.Entity<InstrumentLevel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("instrument_level_pkey");

            entity.ToTable("instrument_level");

            entity.HasIndex(e => e.AppliedByProposalId, "instrument_level_applied_by_proposal_id_776afa8a");

            entity.HasIndex(e => e.Key, "instrument_level_key_c5792410");

            entity.HasIndex(e => e.Key, "instrument_level_key_c5792410_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "instrument_level_key_unique").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "instrument_level_verified_by_agent_id_e544a6dc");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.BindingDefault).HasColumnName("binding_default");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.Rank).HasColumnName("rank");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.InstrumentLevels)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("instrument_level_applied_by_proposal_id_776afa8a_fk_proposal_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.InstrumentLevels)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("instrument_level_verified_by_agent_id_e544a6dc_fk_agent_id");
        });

        modelBuilder.Entity<InstrumentLevelLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("instrument_level_label_pkey");

            entity.ToTable("instrument_level_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "instrument_level_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "instrument_level_label_vocabulary_id_9a7b3345");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.InstrumentLevelLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instrument_level_lab_vocabulary_id_9a7b3345_fk_instrumen");
        });

        modelBuilder.Entity<InstrumentRelation>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("instrument_relation_pkey");

            entity.ToTable("instrument_relation");

            entity.HasIndex(e => e.FromInstrumentId, "instrument_relation_from_instrument_id_3de6ea36");

            entity.HasIndex(e => e.RelationTypeId, "instrument_relation_relation_type_id_9a9edffb");

            entity.HasIndex(e => e.ToInstrumentId, "instrument_relation_to_instrument_id_b45fca4a");

            entity.HasIndex(e => new { e.FromInstrumentId, e.ToInstrumentId, e.RelationTypeId }, "instrument_relation_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.FromInstrumentId).HasColumnName("from_instrument_id");
            entity.Property(e => e.FromRef)
                .HasMaxLength(200)
                .HasColumnName("from_ref");
            entity.Property(e => e.Note).HasColumnName("note");
            entity.Property(e => e.RelationTypeId).HasColumnName("relation_type_id");
            entity.Property(e => e.ToInstrumentId).HasColumnName("to_instrument_id");
            entity.Property(e => e.ToRef)
                .HasMaxLength(200)
                .HasColumnName("to_ref");

            entity.HasOne(d => d.FromInstrument).WithMany(p => p.InstrumentRelationFromInstruments)
                .HasForeignKey(d => d.FromInstrumentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instrument_relation_from_instrument_id_3de6ea36_fk_instrumen");

            entity.HasOne(d => d.RelationType).WithMany(p => p.InstrumentRelations)
                .HasForeignKey(d => d.RelationTypeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instrument_relation_relation_type_id_9a9edffb_fk_relation_");

            entity.HasOne(d => d.ToInstrument).WithMany(p => p.InstrumentRelationToInstruments)
                .HasForeignKey(d => d.ToInstrumentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instrument_relation_to_instrument_id_b45fca4a_fk_instrument_id");
        });

        modelBuilder.Entity<InstrumentSummary>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("instrument_summary_pkey");

            entity.ToTable("instrument_summary");

            entity.HasIndex(e => e.InstrumentId, "instrument_summary_instrument_id_a034530f");

            entity.HasIndex(e => e.LanguageId, "instrument_summary_language_id_bc7406ec");

            entity.HasIndex(e => e.LanguageId, "instrument_summary_language_id_bc7406ec_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => new { e.InstrumentId, e.LanguageId }, "instrument_summary_language_unique").IsUnique();

            entity.HasIndex(e => e.InstrumentId, "instrument_summary_one_original")
                .IsUnique()
                .HasFilter("is_original");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.InstrumentId).HasColumnName("instrument_id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.LanguageId)
                .HasMaxLength(8)
                .HasColumnName("language_id");
            entity.Property(e => e.Text).HasColumnName("text");

            entity.HasOne(d => d.Instrument).WithOne(p => p.InstrumentSummary)
                .HasForeignKey<InstrumentSummary>(d => d.InstrumentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instrument_summary_instrument_id_a034530f_fk_instrument_id");

            entity.HasOne(d => d.Language).WithMany(p => p.InstrumentSummaries)
                .HasPrincipalKey(p => p.Key)
                .HasForeignKey(d => d.LanguageId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instrument_summary_language_id_bc7406ec_fk_language_key");
        });

        modelBuilder.Entity<InstrumentTitle>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("instrument_title_pkey");

            entity.ToTable("instrument_title");

            entity.HasIndex(e => e.InstrumentId, "instrument_title_instrument_id_25c565af");

            entity.HasIndex(e => e.LanguageId, "instrument_title_language_id_73b4410b");

            entity.HasIndex(e => e.LanguageId, "instrument_title_language_id_73b4410b_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => new { e.InstrumentId, e.LanguageId }, "instrument_title_language_unique").IsUnique();

            entity.HasIndex(e => e.InstrumentId, "instrument_title_one_original")
                .IsUnique()
                .HasFilter("is_original");

            entity.HasIndex(e => e.Text, "instrument_title_trgm")
                .HasMethod("gin")
                .HasOperators(new[] { "gin_trgm_ops" });

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.InstrumentId).HasColumnName("instrument_id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.LanguageId)
                .HasMaxLength(8)
                .HasColumnName("language_id");
            entity.Property(e => e.Text).HasColumnName("text");

            entity.HasOne(d => d.Instrument).WithOne(p => p.InstrumentTitle)
                .HasForeignKey<InstrumentTitle>(d => d.InstrumentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instrument_title_instrument_id_25c565af_fk_instrument_id");

            entity.HasOne(d => d.Language).WithMany(p => p.InstrumentTitles)
                .HasPrincipalKey(p => p.Key)
                .HasForeignKey(d => d.LanguageId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instrument_title_language_id_73b4410b_fk_language_key");
        });

        modelBuilder.Entity<InternalItem>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("internal_item_pkey");

            entity.ToTable("internal_item");

            entity.HasIndex(e => e.KindId, "internal_item_kind_id_4c877c3d");

            entity.HasIndex(e => new { e.KindId, e.Name }, "internal_item_kind_name_unique").IsUnique();

            entity.HasIndex(e => e.OrgUnitId, "internal_item_org_unit_id_0d47fb5a");

            entity.HasIndex(e => e.OwnerTeamId, "internal_item_owner_team_id_073bcc10");

            entity.HasIndex(e => e.OwnerUserId, "internal_item_owner_user_id_18413b27");

            entity.HasIndex(e => e.Id, "internal_item_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.ExternalRef)
                .HasMaxLength(200)
                .HasColumnName("external_ref");
            entity.Property(e => e.ExternalSystem)
                .HasMaxLength(100)
                .HasColumnName("external_system");
            entity.Property(e => e.KindId).HasColumnName("kind_id");
            entity.Property(e => e.LastReviewedOn).HasColumnName("last_reviewed_on");
            entity.Property(e => e.Name)
                .HasMaxLength(200)
                .HasColumnName("name");
            entity.Property(e => e.NextReviewOn).HasColumnName("next_review_on");
            entity.Property(e => e.OrgUnitId).HasColumnName("org_unit_id");
            entity.Property(e => e.OwnerTeamId).HasColumnName("owner_team_id");
            entity.Property(e => e.OwnerUserId).HasColumnName("owner_user_id");
            entity.Property(e => e.Reference)
                .HasMaxLength(200)
                .HasColumnName("reference");
            entity.Property(e => e.Url)
                .HasMaxLength(2000)
                .HasColumnName("url");

            entity.HasOne(d => d.Kind).WithMany(p => p.InternalItems)
                .HasForeignKey(d => d.KindId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("internal_item_kind_id_4c877c3d_fk_link_kind_id");

            entity.HasOne(d => d.OrgUnit).WithMany(p => p.InternalItems)
                .HasForeignKey(d => d.OrgUnitId)
                .HasConstraintName("internal_item_org_unit_id_0d47fb5a_fk_org_unit_id");

            entity.HasOne(d => d.OwnerTeam).WithMany(p => p.InternalItems)
                .HasForeignKey(d => d.OwnerTeamId)
                .HasConstraintName("internal_item_owner_team_id_073bcc10_fk_team_id");

            entity.HasOne(d => d.OwnerUser).WithMany(p => p.InternalItems)
                .HasForeignKey(d => d.OwnerUserId)
                .HasConstraintName("internal_item_owner_user_id_18413b27_fk_app_user_id");

            entity.HasOne(d => d.OwnerUserNavigation).WithMany(p => p.InternalItems)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.OwnerUserId)
                .HasConstraintName("internal_item_owner_user_id_same_tenant");
        });

        modelBuilder.Entity<InternalLink>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("internal_link_pkey");

            entity.ToTable("internal_link");

            entity.HasIndex(e => e.CreatedById, "internal_link_created_by_id_475381f7");

            entity.HasIndex(e => e.InternalItemId, "internal_link_internal_item_id_8386ca62");

            entity.HasIndex(e => new { e.TenantObligationId, e.InternalItemId }, "internal_link_live_unique")
                .IsUnique()
                .HasFilter("(removed_at IS NULL)");

            entity.HasIndex(e => e.RemovedById, "internal_link_removed_by_id_97900ea4");

            entity.HasIndex(e => e.TenantObligationId, "internal_link_tenant_obligation_id_c15b321d");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.CreatedById).HasColumnName("created_by_id");
            entity.Property(e => e.ExternalRef)
                .HasMaxLength(200)
                .HasColumnName("external_ref");
            entity.Property(e => e.InternalItemId).HasColumnName("internal_item_id");
            entity.Property(e => e.Label)
                .HasMaxLength(200)
                .HasColumnName("label");
            entity.Property(e => e.RemovedAt).HasColumnName("removed_at");
            entity.Property(e => e.RemovedById).HasColumnName("removed_by_id");
            entity.Property(e => e.TenantObligationId).HasColumnName("tenant_obligation_id");
            entity.Property(e => e.Url)
                .HasMaxLength(2000)
                .HasColumnName("url");

            entity.HasOne(d => d.CreatedBy).WithMany(p => p.InternalLinkCreatedBies)
                .HasForeignKey(d => d.CreatedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("internal_link_created_by_id_475381f7_fk_app_user_id");

            entity.HasOne(d => d.CreatedByNavigation).WithMany(p => p.InternalLinkCreatedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.CreatedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("internal_link_created_by_id_same_tenant");

            entity.HasOne(d => d.InternalItem).WithMany(p => p.InternalLinks)
                .HasForeignKey(d => d.InternalItemId)
                .HasConstraintName("internal_link_internal_item_id_8386ca62_fk_internal_item_id");

            entity.HasOne(d => d.RemovedBy).WithMany(p => p.InternalLinkRemovedBies)
                .HasForeignKey(d => d.RemovedById)
                .HasConstraintName("internal_link_removed_by_id_97900ea4_fk_app_user_id");

            entity.HasOne(d => d.RemovedByNavigation).WithMany(p => p.InternalLinkRemovedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.RemovedById)
                .HasConstraintName("internal_link_removed_by_id_same_tenant");

            entity.HasOne(d => d.TenantObligation).WithMany(p => p.InternalLinks)
                .HasForeignKey(d => d.TenantObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("internal_link_tenant_obligation_id_c15b321d_fk_tenant_ob");
        });

        modelBuilder.Entity<Interpretation>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("interpretation_pkey");

            entity.ToTable("interpretation");

            entity.HasIndex(e => e.AuthorId, "interpretation_author_id_e943034f");

            entity.HasIndex(e => e.TenantObligationId, "interpretation_tenant_obligation_id_fa73c2ef");

            entity.HasIndex(e => new { e.TenantObligationId, e.VersionNumber }, "interpretation_version_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AuthorId).HasColumnName("author_id");
            entity.Property(e => e.Body).HasColumnName("body");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.SupersededAt).HasColumnName("superseded_at");
            entity.Property(e => e.TenantObligationId).HasColumnName("tenant_obligation_id");
            entity.Property(e => e.VersionNumber).HasColumnName("version_number");

            entity.HasOne(d => d.Author).WithMany(p => p.Interpretations)
                .HasForeignKey(d => d.AuthorId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("interpretation_author_id_e943034f_fk_app_user_id");

            entity.HasOne(d => d.AuthorNavigation).WithMany(p => p.Interpretations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.AuthorId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("interpretation_author_id_same_tenant");

            entity.HasOne(d => d.TenantObligation).WithMany(p => p.Interpretations)
                .HasForeignKey(d => d.TenantObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("interpretation_tenant_obligation_id_fa73c2ef_fk_tenant_ob");
        });

        modelBuilder.Entity<Jurisdiction>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("jurisdiction_pkey");

            entity.ToTable("jurisdiction");

            entity.HasIndex(e => e.AppliedByProposalId, "jurisdiction_applied_by_proposal_id_b565280b");

            entity.HasIndex(e => e.DefaultLanguageId, "jurisdiction_default_language_id_53b3e251");

            entity.HasIndex(e => e.Key, "jurisdiction_key_198edb66");

            entity.HasIndex(e => e.Key, "jurisdiction_key_198edb66_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "jurisdiction_key_unique").IsUnique();

            entity.HasIndex(e => e.ParentId, "jurisdiction_parent_id_d988dbcb");

            entity.HasIndex(e => e.VerifiedByAgentId, "jurisdiction_verified_by_agent_id_541adcb8");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.DefaultLanguageId).HasColumnName("default_language_id");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.ParentId).HasColumnName("parent_id");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.Jurisdictions)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("jurisdiction_applied_by_proposal_id_b565280b_fk_proposal_id");

            entity.HasOne(d => d.DefaultLanguage).WithMany(p => p.Jurisdictions)
                .HasForeignKey(d => d.DefaultLanguageId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("jurisdiction_default_language_id_53b3e251_fk_language_id");

            entity.HasOne(d => d.Parent).WithMany(p => p.InverseParent)
                .HasForeignKey(d => d.ParentId)
                .HasConstraintName("jurisdiction_parent_id_d988dbcb_fk_jurisdiction_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.Jurisdictions)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("jurisdiction_verified_by_agent_id_541adcb8_fk_agent_id");
        });

        modelBuilder.Entity<JurisdictionLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("jurisdiction_label_pkey");

            entity.ToTable("jurisdiction_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "jurisdiction_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "jurisdiction_label_vocabulary_id_42190c2e");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.JurisdictionLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("jurisdiction_label_vocabulary_id_42190c2e_fk_jurisdiction_id");
        });

        modelBuilder.Entity<Language>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("language_pkey");

            entity.ToTable("language");

            entity.HasIndex(e => e.Key, "language_key_592290f0_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "language_key_key").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.Key)
                .HasMaxLength(8)
                .HasColumnName("key");
            entity.Property(e => e.Name)
                .HasMaxLength(80)
                .HasColumnName("name");
            entity.Property(e => e.TextSearchConfig)
                .HasMaxLength(40)
                .HasColumnName("text_search_config");
        });

        modelBuilder.Entity<LibraryTag>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("library_tag_pkey");

            entity.ToTable("library_tag");

            entity.HasIndex(e => e.AppliedByProposalId, "library_tag_applied_by_proposal_id_90c4a216");

            entity.HasIndex(e => e.Key, "library_tag_key_46fd2ee9");

            entity.HasIndex(e => e.Key, "library_tag_key_46fd2ee9_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "library_tag_key_unique").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "library_tag_verified_by_agent_id_1b4a7c45");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.LibraryTags)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("library_tag_applied_by_proposal_id_90c4a216_fk_proposal_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.LibraryTags)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("library_tag_verified_by_agent_id_1b4a7c45_fk_agent_id");
        });

        modelBuilder.Entity<LibraryTagLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("library_tag_label_pkey");

            entity.ToTable("library_tag_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "library_tag_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "library_tag_label_vocabulary_id_77fbc852");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.LibraryTagLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("library_tag_label_vocabulary_id_77fbc852_fk_library_tag_id");
        });

        modelBuilder.Entity<Licence>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("licence_pkey");

            entity.ToTable("licence");

            entity.HasIndex(e => e.AuthorityId, "licence_authority_id_da9a1000");

            entity.HasIndex(e => e.LicenceTypeId, "licence_licence_type_id_182a291f");

            entity.HasIndex(e => e.OrgUnitId, "licence_org_unit_id_f635b8b0");

            entity.HasIndex(e => e.OwnerTeamId, "licence_owner_team_id_89732a36");

            entity.HasIndex(e => e.OwnerUserId, "licence_owner_user_id_d7384db4");

            entity.HasIndex(e => e.Id, "licence_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AuthorityId).HasColumnName("authority_id");
            entity.Property(e => e.GrantedOn).HasColumnName("granted_on");
            entity.Property(e => e.IssuedOn).HasColumnName("issued_on");
            entity.Property(e => e.Issuer)
                .HasMaxLength(200)
                .HasColumnName("issuer");
            entity.Property(e => e.LicenceTypeId).HasColumnName("licence_type_id");
            entity.Property(e => e.NextAuditOn).HasColumnName("next_audit_on");
            entity.Property(e => e.Number)
                .HasMaxLength(100)
                .HasColumnName("number");
            entity.Property(e => e.OrgUnitId).HasColumnName("org_unit_id");
            entity.Property(e => e.OwnerTeamId).HasColumnName("owner_team_id");
            entity.Property(e => e.OwnerUserId).HasColumnName("owner_user_id");
            entity.Property(e => e.Reference)
                .HasMaxLength(200)
                .HasColumnName("reference");
            entity.Property(e => e.ScopeNote).HasColumnName("scope_note");
            entity.Property(e => e.ScopeStatement).HasColumnName("scope_statement");
            entity.Property(e => e.ValidUntil).HasColumnName("valid_until");
            entity.Property(e => e.Version).HasColumnName("version");
            entity.Property(e => e.WithdrawnOn).HasColumnName("withdrawn_on");

            entity.HasOne(d => d.Authority).WithMany(p => p.Licences)
                .HasForeignKey(d => d.AuthorityId)
                .HasConstraintName("licence_authority_id_da9a1000_fk_authority_id");

            entity.HasOne(d => d.LicenceType).WithMany(p => p.Licences)
                .HasForeignKey(d => d.LicenceTypeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("licence_licence_type_id_182a291f_fk_taxonomy_term_id");

            entity.HasOne(d => d.OrgUnit).WithMany(p => p.Licences)
                .HasForeignKey(d => d.OrgUnitId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("licence_org_unit_id_f635b8b0_fk_org_unit_id");

            entity.HasOne(d => d.OwnerTeam).WithMany(p => p.Licences)
                .HasForeignKey(d => d.OwnerTeamId)
                .HasConstraintName("licence_owner_team_id_89732a36_fk_team_id");

            entity.HasOne(d => d.OwnerUser).WithMany(p => p.Licences)
                .HasForeignKey(d => d.OwnerUserId)
                .HasConstraintName("licence_owner_user_id_d7384db4_fk_app_user_id");

            entity.HasOne(d => d.OwnerUserNavigation).WithMany(p => p.Licences)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.OwnerUserId)
                .HasConstraintName("licence_owner_user_id_same_tenant");
        });

        modelBuilder.Entity<LicenceServiceTerm>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("licence_service_term_pkey");

            entity.ToTable("licence_service_term");

            entity.HasIndex(e => e.LicenceId, "licence_service_term_licence_id_cffb3e5b");

            entity.HasIndex(e => e.TermId, "licence_service_term_term_id_3ff138d8");

            entity.HasIndex(e => new { e.LicenceId, e.TermId }, "licence_service_term_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.LicenceId).HasColumnName("licence_id");
            entity.Property(e => e.TermId).HasColumnName("term_id");

            entity.HasOne(d => d.Licence).WithMany(p => p.LicenceServiceTerms)
                .HasForeignKey(d => d.LicenceId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("licence_service_term_licence_id_cffb3e5b_fk_licence_id");

            entity.HasOne(d => d.Term).WithMany(p => p.LicenceServiceTerms)
                .HasForeignKey(d => d.TermId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("licence_service_term_term_id_3ff138d8_fk_taxonomy_term_id");
        });

        modelBuilder.Entity<LinkKind>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("link_kind_pkey");

            entity.ToTable("link_kind");

            entity.HasIndex(e => e.Key, "link_kind_key_c171abed");

            entity.HasIndex(e => e.Key, "link_kind_key_c171abed_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "link_kind_key_unique").IsUnique();

            entity.HasIndex(e => e.Id, "link_kind_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<LinkKindLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("link_kind_label_pkey");

            entity.ToTable("link_kind_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "link_kind_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "link_kind_label_vocabulary_id_1f21bb1f");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.LinkKindLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("link_kind_label_vocabulary_id_1f21bb1f_fk_link_kind_id");
        });

        modelBuilder.Entity<LoginEvent>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("login_event_pkey");

            entity.ToTable("login_event");

            entity.HasIndex(e => e.OccurredAt, "login_event_tenant_time");

            entity.HasIndex(e => e.UserId, "login_event_user_id_c3410761");

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.Email)
                .HasColumnType("citext")
                .HasColumnName("email");
            entity.Property(e => e.Event)
                .HasMaxLength(32)
                .HasColumnName("event");
            entity.Property(e => e.FailureReason)
                .HasMaxLength(100)
                .HasColumnName("failure_reason");
            entity.Property(e => e.Ip).HasColumnName("ip");
            entity.Property(e => e.MachinePrincipalId).HasColumnName("machine_principal_id");
            entity.Property(e => e.Method)
                .HasMaxLength(16)
                .HasColumnName("method");
            entity.Property(e => e.OccurredAt).HasColumnName("occurred_at");
            entity.Property(e => e.Success).HasColumnName("success");
            entity.Property(e => e.UserAgent)
                .HasMaxLength(500)
                .HasColumnName("user_agent");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.MachinePrincipal).WithMany(p => p.LoginEvents)
                .HasForeignKey(d => d.MachinePrincipalId)
                .HasConstraintName("login_event_machine_principal_id_fkey");

            entity.HasOne(d => d.User).WithMany(p => p.LoginEvents)
                .HasForeignKey(d => d.UserId)
                .HasConstraintName("login_event_user_id_c3410761_fk_app_user_id");
        });

        modelBuilder.Entity<MachinePrincipal>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("machine_principal_pkey");

            entity.ToTable("machine_principal");

            entity.HasIndex(e => new { e.Issuer, e.Subject }, "machine_principal_subject_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AgentAccessId).HasColumnName("agent_access_id");
            entity.Property(e => e.AgentId).HasColumnName("agent_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.CreatedById).HasColumnName("created_by_id");
            entity.Property(e => e.Issuer)
                .HasMaxLength(16)
                .HasColumnName("issuer");
            entity.Property(e => e.Kind)
                .HasMaxLength(16)
                .HasColumnName("kind");
            entity.Property(e => e.LastUsedAt).HasColumnName("last_used_at");
            entity.Property(e => e.Name)
                .HasMaxLength(200)
                .HasColumnName("name");
            entity.Property(e => e.RevokedAt).HasColumnName("revoked_at");
            entity.Property(e => e.Scopes)
                .HasColumnType("character varying(32)[]")
                .HasColumnName("scopes");
            entity.Property(e => e.Subject)
                .HasMaxLength(320)
                .HasColumnName("subject");

            entity.HasOne(d => d.AgentAccess).WithMany(p => p.MachinePrincipals)
                .HasForeignKey(d => d.AgentAccessId)
                .HasConstraintName("machine_principal_agent_access_id_fkey");

            entity.HasOne(d => d.Agent).WithMany(p => p.MachinePrincipals)
                .HasForeignKey(d => d.AgentId)
                .HasConstraintName("machine_principal_agent_id_fkey");

            entity.HasOne(d => d.CreatedBy).WithMany(p => p.MachinePrincipals)
                .HasForeignKey(d => d.CreatedById)
                .HasConstraintName("machine_principal_created_by_id_fkey");
        });

        modelBuilder.Entity<Membership>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("membership_pkey");

            entity.ToTable("membership");

            entity.HasIndex(e => e.DelegateId, "membership_delegate_id_1110721d");

            entity.HasIndex(e => e.InvitedById, "membership_invited_by_id_4be19daa");

            entity.HasIndex(e => e.UserId, "membership_tenant_user_unique").IsUnique();

            entity.HasIndex(e => e.UserId, "membership_user_id_3409a104");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.DeactivatedAt).HasColumnName("deactivated_at");
            entity.Property(e => e.DelegateId).HasColumnName("delegate_id");
            entity.Property(e => e.InvitedById).HasColumnName("invited_by_id");
            entity.Property(e => e.LastVisitAt).HasColumnName("last_visit_at");
            entity.Property(e => e.NotificationPrefs)
                .HasColumnType("jsonb")
                .HasColumnName("notification_prefs");
            entity.Property(e => e.OutOfOfficeUntil).HasColumnName("out_of_office_until");
            entity.Property(e => e.Title)
                .HasMaxLength(200)
                .HasColumnName("title");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.Delegate).WithMany(p => p.MembershipDelegates)
                .HasForeignKey(d => d.DelegateId)
                .HasConstraintName("membership_delegate_id_1110721d_fk_app_user_id");

            entity.HasOne(d => d.InvitedBy).WithMany(p => p.MembershipInvitedBies)
                .HasForeignKey(d => d.InvitedById)
                .HasConstraintName("membership_invited_by_id_4be19daa_fk_app_user_id");

            entity.HasOne(d => d.User).WithOne(p => p.MembershipUser)
                .HasForeignKey<Membership>(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("membership_user_id_3409a104_fk_app_user_id");
        });

        modelBuilder.Entity<MembershipRole>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("membership_role_pkey");

            entity.ToTable("membership_role");

            entity.HasIndex(e => e.MembershipId, "membership_role_membership_id_43aa3268");

            entity.HasIndex(e => e.RoleId, "membership_role_role_id_66293d6b");

            entity.HasIndex(e => new { e.MembershipId, e.RoleId }, "membership_role_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.MembershipId).HasColumnName("membership_id");
            entity.Property(e => e.RoleId).HasColumnName("role_id");

            entity.HasOne(d => d.Membership).WithMany(p => p.MembershipRoles)
                .HasForeignKey(d => d.MembershipId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("membership_role_membership_id_43aa3268_fk_membership_id");

            entity.HasOne(d => d.Role).WithMany(p => p.MembershipRoles)
                .HasForeignKey(d => d.RoleId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("membership_role_role_id_66293d6b_fk_tenant_role_id");
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("notification_pkey");

            entity.ToTable("notification");

            entity.HasIndex(e => new { e.UserId, e.CreatedAt }, "notification_inbox_idx")
                .IsDescending(false, true)
                .HasFilter("(read_at IS NULL)");

            entity.HasIndex(e => e.OnBehalfOfId, "notification_on_behalf_of_id_52e9610a");

            entity.HasIndex(e => e.UserId, "notification_user_id_1002fc38");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.EmailedAt).HasColumnName("emailed_at");
            entity.Property(e => e.Kind)
                .HasMaxLength(32)
                .HasColumnName("kind");
            entity.Property(e => e.OnBehalfOfId).HasColumnName("on_behalf_of_id");
            entity.Property(e => e.ReadAt).HasColumnName("read_at");
            entity.Property(e => e.SubjectId).HasColumnName("subject_id");
            entity.Property(e => e.SubjectType)
                .HasMaxLength(64)
                .HasColumnName("subject_type");
            entity.Property(e => e.Title).HasColumnName("title");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.OnBehalfOf).WithMany(p => p.NotificationOnBehalfOfs)
                .HasForeignKey(d => d.OnBehalfOfId)
                .HasConstraintName("notification_on_behalf_of_id_52e9610a_fk_app_user_id");

            entity.HasOne(d => d.OnBehalfOfNavigation).WithMany(p => p.NotificationOnBehalfOfNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.OnBehalfOfId)
                .HasConstraintName("notification_on_behalf_of_member");

            entity.HasOne(d => d.User).WithMany(p => p.NotificationUsers)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("notification_user_id_1002fc38_fk_app_user_id");

            entity.HasOne(d => d.UserNavigation).WithMany(p => p.NotificationUserNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("notification_user_is_member");
        });

        modelBuilder.Entity<Obligation>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("obligation_pkey");

            entity.ToTable("obligation");

            entity.HasIndex(e => e.DutyTypeId, "obligation_duty_type_id_15054675");

            entity.HasIndex(e => e.InstrumentId, "obligation_instrument_id_4de013bc");

            entity.HasIndex(e => e.StableKey, "obligation_stable_key_d98ce411_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.StableKey, "obligation_stable_key_key").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "obligation_verified_by_agent_id_b39a443b");

            entity.HasIndex(e => e.VerifiedById, "obligation_verified_by_id_693cd7e8");

            entity.HasIndex(e => e.LastVerifiedAt, "obligation_verified_idx");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.CreatedByAgentRun).HasColumnName("created_by_agent_run");
            entity.Property(e => e.CreatedModel)
                .HasMaxLength(200)
                .HasColumnName("created_model");
            entity.Property(e => e.CreatedOrigin)
                .HasMaxLength(16)
                .HasColumnName("created_origin");
            entity.Property(e => e.DutyTypeId).HasColumnName("duty_type_id");
            entity.Property(e => e.InstrumentId).HasColumnName("instrument_id");
            entity.Property(e => e.LastVerifiedAt).HasColumnName("last_verified_at");
            entity.Property(e => e.Private).HasColumnName("private");
            entity.Property(e => e.ProductScope).HasColumnName("product_scope");
            entity.Property(e => e.RefLabel)
                .HasMaxLength(200)
                .HasColumnName("ref_label");
            entity.Property(e => e.Retention).HasColumnName("retention");
            entity.Property(e => e.SanctionExposure).HasColumnName("sanction_exposure");
            entity.Property(e => e.SourceLabel)
                .HasMaxLength(500)
                .HasColumnName("source_label");
            entity.Property(e => e.SourceUrl)
                .HasMaxLength(2000)
                .HasColumnName("source_url");
            entity.Property(e => e.StableKey)
                .HasMaxLength(120)
                .HasColumnName("stable_key");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.TriggerFrequency).HasColumnName("trigger_frequency");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedById).HasColumnName("verified_by_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");

            entity.HasOne(d => d.DutyType).WithMany(p => p.Obligations)
                .HasForeignKey(d => d.DutyTypeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_duty_type_id_15054675_fk_duty_type_id");

            entity.HasOne(d => d.Instrument).WithMany(p => p.Obligations)
                .HasForeignKey(d => d.InstrumentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_instrument_id_4de013bc_fk_instrument_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.Obligations)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("obligation_verified_by_agent_id_b39a443b_fk_agent_id");

            entity.HasOne(d => d.VerifiedBy).WithMany(p => p.Obligations)
                .HasForeignKey(d => d.VerifiedById)
                .HasConstraintName("obligation_verified_by_id_693cd7e8_fk_app_user_id");
        });

        modelBuilder.Entity<ObligationProvision>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("obligation_provision_pkey");

            entity.ToTable("obligation_provision");

            entity.HasIndex(e => e.ObligationId, "obligation_provision_obligation_id_323433e5");

            entity.HasIndex(e => e.ProvisionId, "obligation_provision_provision_id_214a4c62");

            entity.HasIndex(e => new { e.ObligationId, e.ProvisionId }, "obligation_provision_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.ObligationId).HasColumnName("obligation_id");
            entity.Property(e => e.ProvisionId).HasColumnName("provision_id");

            entity.HasOne(d => d.Obligation).WithMany(p => p.ObligationProvisions)
                .HasForeignKey(d => d.ObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_provision_obligation_id_323433e5_fk_obligation_id");

            entity.HasOne(d => d.Provision).WithMany(p => p.ObligationProvisions)
                .HasForeignKey(d => d.ProvisionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_provision_provision_id_214a4c62_fk_provision_id");
        });

        modelBuilder.Entity<ObligationRelation>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("obligation_relation_pkey");

            entity.ToTable("obligation_relation");

            entity.HasIndex(e => e.FromObligationId, "obligation_relation_from_obligation_id_b36ec2c2");

            entity.HasIndex(e => e.RelationTypeId, "obligation_relation_relation_type_id_b27b41b8");

            entity.HasIndex(e => e.ToObligationId, "obligation_relation_to_obligation_id_985990d0");

            entity.HasIndex(e => new { e.FromObligationId, e.ToObligationId }, "obligation_relation_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.FromObligationId).HasColumnName("from_obligation_id");
            entity.Property(e => e.RelationTypeId).HasColumnName("relation_type_id");
            entity.Property(e => e.ToObligationId).HasColumnName("to_obligation_id");

            entity.HasOne(d => d.FromObligation).WithMany(p => p.ObligationRelationFromObligations)
                .HasForeignKey(d => d.FromObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_relation_from_obligation_id_b36ec2c2_fk_obligatio");

            entity.HasOne(d => d.RelationType).WithMany(p => p.ObligationRelations)
                .HasForeignKey(d => d.RelationTypeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_relation_relation_type_id_b27b41b8_fk_relation_");

            entity.HasOne(d => d.ToObligation).WithMany(p => p.ObligationRelationToObligations)
                .HasForeignKey(d => d.ToObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_relation_to_obligation_id_985990d0_fk_obligation_id");
        });

        modelBuilder.Entity<ObligationSummary>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("obligation_summary_pkey");

            entity.ToTable("obligation_summary");

            entity.HasIndex(e => e.LanguageId, "obligation_summary_language_id_90995887");

            entity.HasIndex(e => e.LanguageId, "obligation_summary_language_id_90995887_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => new { e.VersionId, e.LanguageId }, "obligation_summary_language_unique").IsUnique();

            entity.HasIndex(e => e.VersionId, "obligation_summary_one_original")
                .IsUnique()
                .HasFilter("is_original");

            entity.HasIndex(e => e.VersionId, "obligation_summary_version_id_ba410b1b");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.LanguageId)
                .HasMaxLength(8)
                .HasColumnName("language_id");
            entity.Property(e => e.Text).HasColumnName("text");
            entity.Property(e => e.VersionId).HasColumnName("version_id");

            entity.HasOne(d => d.Language).WithMany(p => p.ObligationSummaries)
                .HasPrincipalKey(p => p.Key)
                .HasForeignKey(d => d.LanguageId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_summary_language_id_90995887_fk_language_key");

            entity.HasOne(d => d.Version).WithOne(p => p.ObligationSummary)
                .HasForeignKey<ObligationSummary>(d => d.VersionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_summary_version_id_ba410b1b_fk_obligation_version_id");
        });

        modelBuilder.Entity<ObligationTag>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("obligation_tag_pkey");

            entity.ToTable("obligation_tag");

            entity.HasIndex(e => e.ObligationId, "obligation_tag_obligation_id_6097609c");

            entity.HasIndex(e => e.TagId, "obligation_tag_tag_id_1552a966");

            entity.HasIndex(e => new { e.ObligationId, e.TagId }, "obligation_tag_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.ObligationId).HasColumnName("obligation_id");
            entity.Property(e => e.TagId).HasColumnName("tag_id");

            entity.HasOne(d => d.Obligation).WithMany(p => p.ObligationTags)
                .HasForeignKey(d => d.ObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_tag_obligation_id_6097609c_fk_obligation_id");

            entity.HasOne(d => d.Tag).WithMany(p => p.ObligationTags)
                .HasForeignKey(d => d.TagId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_tag_tag_id_1552a966_fk_library_tag_id");
        });

        modelBuilder.Entity<ObligationTerm>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("obligation_term_pkey");

            entity.ToTable("obligation_term");

            entity.HasIndex(e => e.ObligationId, "obligation_term_obligation_id_21652fa1");

            entity.HasIndex(e => e.TermId, "obligation_term_term_id_46a83fdb");

            entity.HasIndex(e => new { e.ObligationId, e.TermId }, "obligation_term_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.ObligationId).HasColumnName("obligation_id");
            entity.Property(e => e.TermId).HasColumnName("term_id");

            entity.HasOne(d => d.Obligation).WithMany(p => p.ObligationTerms)
                .HasForeignKey(d => d.ObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_term_obligation_id_21652fa1_fk_obligation_id");

            entity.HasOne(d => d.Term).WithMany(p => p.ObligationTerms)
                .HasForeignKey(d => d.TermId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_term_term_id_46a83fdb_fk_taxonomy_term_id");
        });

        modelBuilder.Entity<ObligationTitle>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("obligation_title_pkey");

            entity.ToTable("obligation_title");

            entity.HasIndex(e => e.LanguageId, "obligation_title_language_id_776e45d4");

            entity.HasIndex(e => e.LanguageId, "obligation_title_language_id_776e45d4_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => new { e.ObligationId, e.LanguageId }, "obligation_title_language_unique").IsUnique();

            entity.HasIndex(e => e.ObligationId, "obligation_title_obligation_id_b2f929b6");

            entity.HasIndex(e => e.ObligationId, "obligation_title_one_original")
                .IsUnique()
                .HasFilter("is_original");

            entity.HasIndex(e => e.Text, "obligation_title_trgm")
                .HasMethod("gin")
                .HasOperators(new[] { "gin_trgm_ops" });

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.LanguageId)
                .HasMaxLength(8)
                .HasColumnName("language_id");
            entity.Property(e => e.ObligationId).HasColumnName("obligation_id");
            entity.Property(e => e.Text).HasColumnName("text");

            entity.HasOne(d => d.Language).WithMany(p => p.ObligationTitles)
                .HasPrincipalKey(p => p.Key)
                .HasForeignKey(d => d.LanguageId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_title_language_id_776e45d4_fk_language_key");

            entity.HasOne(d => d.Obligation).WithOne(p => p.ObligationTitle)
                .HasForeignKey<ObligationTitle>(d => d.ObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_title_obligation_id_b2f929b6_fk_obligation_id");
        });

        modelBuilder.Entity<ObligationVersion>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("obligation_version_pkey");

            entity.ToTable("obligation_version");

            entity.HasIndex(e => e.AppliedByProposalId, "obligation_version_applied_by_proposal_id_9547a7ef");

            entity.HasIndex(e => e.ApprovedById, "obligation_version_approved_by_id_0673ff17");

            entity.HasIndex(e => new { e.ObligationId, e.EffectiveFrom }, "obligation_version_asof_idx");

            entity.HasIndex(e => e.ObligationId, "obligation_version_obligation_id_d30678cb");

            entity.HasIndex(e => new { e.ObligationId, e.VersionNumber }, "obligation_version_unique").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "obligation_version_verified_by_agent_id_68f996c7");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.ApprovedAt).HasColumnName("approved_at");
            entity.Property(e => e.ApprovedById).HasColumnName("approved_by_id");
            entity.Property(e => e.CausedByChange).HasColumnName("caused_by_change");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.EffectiveFrom).HasColumnName("effective_from");
            entity.Property(e => e.EffectiveFromPrecision)
                .HasMaxLength(8)
                .HasColumnName("effective_from_precision");
            entity.Property(e => e.ObligationId).HasColumnName("obligation_id");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.VersionNumber).HasColumnName("version_number");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.ObligationVersions)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("obligation_version_applied_by_proposal__9547a7ef_fk_proposal_");

            entity.HasOne(d => d.ApprovedBy).WithMany(p => p.ObligationVersions)
                .HasForeignKey(d => d.ApprovedById)
                .HasConstraintName("obligation_version_approved_by_id_0673ff17_fk_app_user_id");

            entity.HasOne(d => d.Obligation).WithMany(p => p.ObligationVersions)
                .HasForeignKey(d => d.ObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("obligation_version_obligation_id_d30678cb_fk_obligation_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.ObligationVersions)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("obligation_version_verified_by_agent_id_68f996c7_fk_agent_id");
        });

        modelBuilder.Entity<OrgUnit>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("org_unit_pkey");

            entity.ToTable("org_unit");

            entity.HasIndex(e => e.EntityTermId, "org_unit_entity_term_id_4dfef680");

            entity.HasIndex(e => e.HeadUserId, "org_unit_head_user_id_62df4503");

            entity.HasIndex(e => e.ParentId, "org_unit_parent_id_6ae0d3ba");

            entity.HasIndex(e => e.Id, "org_unit_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.CountryCode)
                .HasMaxLength(2)
                .HasColumnName("country_code");
            entity.Property(e => e.EntityTermId).HasColumnName("entity_term_id");
            entity.Property(e => e.HeadUserId).HasColumnName("head_user_id");
            entity.Property(e => e.Kind)
                .HasMaxLength(16)
                .HasColumnName("kind");
            entity.Property(e => e.Lei)
                .HasMaxLength(20)
                .HasColumnName("lei");
            entity.Property(e => e.Name)
                .HasMaxLength(200)
                .HasColumnName("name");
            entity.Property(e => e.OrgNumber)
                .HasMaxLength(40)
                .HasColumnName("org_number");
            entity.Property(e => e.ParentId).HasColumnName("parent_id");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.EntityTerm).WithMany(p => p.OrgUnits)
                .HasForeignKey(d => d.EntityTermId)
                .HasConstraintName("org_unit_entity_term_id_4dfef680_fk_taxonomy_term_id");

            entity.HasOne(d => d.HeadUser).WithMany(p => p.OrgUnits)
                .HasForeignKey(d => d.HeadUserId)
                .HasConstraintName("org_unit_head_user_id_62df4503_fk_app_user_id");

            entity.HasOne(d => d.HeadUserNavigation).WithMany(p => p.OrgUnits)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.HeadUserId)
                .HasConstraintName("org_unit_head_user_id_same_tenant");

            entity.HasOne(d => d.Parent).WithMany(p => p.InverseParent)
                .HasForeignKey(d => d.ParentId)
                .HasConstraintName("org_unit_parent_id_6ae0d3ba_fk_org_unit_id");
        });

        modelBuilder.Entity<Organisation>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_pkey");

            entity.ToTable("organisation");

            entity.HasIndex(e => e.DefaultLanguageId, "tenant_default_language_id_f95c42fc");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AiEnabled).HasColumnName("ai_enabled");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.DefaultLanguageId).HasColumnName("default_language_id");
            entity.Property(e => e.DigestWeekday)
                .HasMaxLength(16)
                .HasColumnName("digest_weekday");
            entity.Property(e => e.EscalateAfterDays).HasColumnName("escalate_after_days");
            entity.Property(e => e.EscalateToRole)
                .HasMaxLength(80)
                .HasColumnName("escalate_to_role");
            entity.Property(e => e.Name)
                .HasMaxLength(200)
                .HasColumnName("name");
            entity.Property(e => e.ReminderDaysBefore).HasColumnName("reminder_days_before");
            entity.Property(e => e.ReviewReminderDaysBefore).HasColumnName("review_reminder_days_before");
            entity.Property(e => e.Timezone)
                .HasMaxLength(64)
                .HasColumnName("timezone");
            entity.Property(e => e.TriageTargetHours).HasColumnName("triage_target_hours");

            entity.HasOne(d => d.DefaultLanguage).WithMany(p => p.Organisations)
                .HasForeignKey(d => d.DefaultLanguageId)
                .HasConstraintName("tenant_default_language_id_f95c42fc_fk_language_id");
        });

        modelBuilder.Entity<OutboxCursor>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("outbox_cursor_pkey");

            entity.ToTable("outbox_cursor");

            entity.HasIndex(e => e.Name, "outbox_cursor_name_4fc1e967_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Name, "outbox_cursor_name_key").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.LastCreated).HasColumnName("last_created");
            entity.Property(e => e.LastId).HasColumnName("last_id");
            entity.Property(e => e.Name)
                .HasMaxLength(50)
                .HasColumnName("name");
            entity.Property(e => e.RetryNotBefore).HasColumnName("retry_not_before");
            entity.Property(e => e.Updated).HasColumnName("updated");
        });

        modelBuilder.Entity<OutboxEvent>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("outbox_event_pkey");

            entity.ToTable("outbox_event");

            entity.HasIndex(e => e.AuditEventId, "outbox_event_audit_event_id_fa169877");

            entity.HasIndex(e => new { e.PublishedAt, e.Created }, "outbox_event_pending");

            entity.HasIndex(e => new { e.Created, e.Id }, "outbox_event_zone_pending").HasFilter("(published_at IS NULL)");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Attempts).HasColumnName("attempts");
            entity.Property(e => e.AuditEventId).HasColumnName("audit_event_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.LastError)
                .HasMaxLength(500)
                .HasColumnName("last_error");
            entity.Property(e => e.Payload)
                .HasColumnType("jsonb")
                .HasColumnName("payload");
            entity.Property(e => e.PublishedAt).HasColumnName("published_at");
            entity.Property(e => e.Topic)
                .HasMaxLength(100)
                .HasColumnName("topic");

            entity.HasOne(d => d.AuditEvent).WithMany(p => p.OutboxEvents)
                .HasForeignKey(d => d.AuditEventId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("outbox_event_audit_event_id_fa169877_fk_audit_event_id");
        });

        modelBuilder.Entity<Participant>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("participant_pkey");

            entity.ToTable("participant");

            entity.HasIndex(e => e.AddedById, "participant_added_by_id_23e3dd60");

            entity.HasIndex(e => e.CaseId, "participant_case_id_049aebc0");

            entity.HasIndex(e => e.CaseId, "participant_live_case_idx").HasFilter("(removed_at IS NULL)");

            entity.HasIndex(e => e.TenantObligationId, "participant_live_entry_idx").HasFilter("(removed_at IS NULL)");

            entity.HasIndex(e => e.TeamId, "participant_live_team_idx").HasFilter("(removed_at IS NULL)");

            entity.HasIndex(e => new { e.TenantObligationId, e.CaseId, e.UserId, e.TeamId }, "participant_live_unique")
                .IsUnique()
                .HasFilter("(removed_at IS NULL)")
                .AreNullsDistinct(false);

            entity.HasIndex(e => e.UserId, "participant_live_user_idx").HasFilter("(removed_at IS NULL)");

            entity.HasIndex(e => e.RemovedById, "participant_removed_by_id_f25f0ac1");

            entity.HasIndex(e => e.TeamId, "participant_team_id_11757b04");

            entity.HasIndex(e => e.TenantObligationId, "participant_tenant_obligation_id_519fb7c3");

            entity.HasIndex(e => e.UserId, "participant_user_id_8d68cba9");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AddedAt).HasColumnName("added_at");
            entity.Property(e => e.AddedById).HasColumnName("added_by_id");
            entity.Property(e => e.CaseId).HasColumnName("case_id");
            entity.Property(e => e.RemovedAt).HasColumnName("removed_at");
            entity.Property(e => e.RemovedById).HasColumnName("removed_by_id");
            entity.Property(e => e.TeamId).HasColumnName("team_id");
            entity.Property(e => e.TenantObligationId).HasColumnName("tenant_obligation_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.AddedBy).WithMany(p => p.ParticipantAddedBies)
                .HasForeignKey(d => d.AddedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("participant_added_by_id_23e3dd60_fk_app_user_id");

            entity.HasOne(d => d.AddedByNavigation).WithMany(p => p.ParticipantAddedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.AddedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("participant_added_by_id_same_tenant");

            entity.HasOne(d => d.Case).WithMany(p => p.Participants)
                .HasForeignKey(d => d.CaseId)
                .HasConstraintName("participant_case_id_049aebc0_fk_change_case_id");

            entity.HasOne(d => d.RemovedBy).WithMany(p => p.ParticipantRemovedBies)
                .HasForeignKey(d => d.RemovedById)
                .HasConstraintName("participant_removed_by_id_f25f0ac1_fk_app_user_id");

            entity.HasOne(d => d.RemovedByNavigation).WithMany(p => p.ParticipantRemovedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.RemovedById)
                .HasConstraintName("participant_removed_by_id_same_tenant");

            entity.HasOne(d => d.Team).WithMany(p => p.Participants)
                .HasForeignKey(d => d.TeamId)
                .HasConstraintName("participant_team_id_11757b04_fk_team_id");

            entity.HasOne(d => d.TenantObligation).WithMany(p => p.Participants)
                .HasForeignKey(d => d.TenantObligationId)
                .HasConstraintName("participant_tenant_obligation_id_519fb7c3_fk_tenant_ob");

            entity.HasOne(d => d.User).WithMany(p => p.ParticipantUsers)
                .HasForeignKey(d => d.UserId)
                .HasConstraintName("participant_user_id_8d68cba9_fk_app_user_id");

            entity.HasOne(d => d.UserNavigation).WithMany(p => p.ParticipantUserNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.UserId)
                .HasConstraintName("participant_user_id_same_tenant");
        });

        modelBuilder.Entity<PlatformRole>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("platform_role_pkey");

            entity.ToTable("platform_role");

            entity.HasIndex(e => e.EntraAppRole, "platform_role_entra_app_role_unique").IsUnique();

            entity.HasIndex(e => e.Key, "platform_role_key_af2141cd");

            entity.HasIndex(e => e.Key, "platform_role_key_af2141cd_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "platform_role_key_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.EntraAppRole)
                .HasMaxLength(120)
                .HasColumnName("entra_app_role");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.Permissions)
                .HasColumnType("character varying(64)[]")
                .HasColumnName("permissions");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
        });

        modelBuilder.Entity<PlatformRoleAssignment>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("platform_role_assignment_pkey");

            entity.ToTable("platform_role_assignment");

            entity.HasIndex(e => e.RoleId, "platform_role_assignment_role_id_59c8d410");

            entity.HasIndex(e => new { e.UserId, e.RoleId }, "platform_role_assignment_unique").IsUnique();

            entity.HasIndex(e => e.UserId, "platform_role_assignment_user_id_e2307df7");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.RoleId).HasColumnName("role_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.Role).WithMany(p => p.PlatformRoleAssignments)
                .HasForeignKey(d => d.RoleId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("platform_role_assignment_role_id_59c8d410_fk_platform_role_id");

            entity.HasOne(d => d.User).WithMany(p => p.PlatformRoleAssignments)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("platform_role_assignment_user_id_e2307df7_fk_app_user_id");
        });

        modelBuilder.Entity<PlatformRoleLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("platform_role_label_pkey");

            entity.ToTable("platform_role_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "platform_role_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "platform_role_label_vocabulary_id_61908eab");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.PlatformRoleLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("platform_role_label_vocabulary_id_61908eab_fk_platform_role_id");
        });

        modelBuilder.Entity<ProblemReport>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("problem_report_pkey");

            entity.ToTable("problem_report");

            entity.HasIndex(e => e.ClosedById, "problem_report_closed_by_id_58da2a3e");

            entity.HasIndex(e => e.LanguageId, "problem_report_language_id_0f664a43");

            entity.HasIndex(e => e.LanguageId, "problem_report_language_id_0f664a43_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.ReporterId, "problem_report_reporter_id_d5afc666");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.ClosedAt).HasColumnName("closed_at");
            entity.Property(e => e.ClosedById).HasColumnName("closed_by_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.LanguageId)
                .HasMaxLength(8)
                .HasColumnName("language_id");
            entity.Property(e => e.ReporterId).HasColumnName("reporter_id");
            entity.Property(e => e.ResolutionNote).HasColumnName("resolution_note");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.SubjectId).HasColumnName("subject_id");
            entity.Property(e => e.SubjectType)
                .HasMaxLength(32)
                .HasColumnName("subject_type");
            entity.Property(e => e.Text).HasColumnName("text");
            entity.Property(e => e.VersionNumber).HasColumnName("version_number");

            entity.HasOne(d => d.ClosedBy).WithMany(p => p.ProblemReportClosedBies)
                .HasForeignKey(d => d.ClosedById)
                .HasConstraintName("problem_report_closed_by_id_58da2a3e_fk_app_user_id");

            entity.HasOne(d => d.Language).WithMany(p => p.ProblemReports)
                .HasPrincipalKey(p => p.Key)
                .HasForeignKey(d => d.LanguageId)
                .HasConstraintName("problem_report_language_id_0f664a43_fk_language_key");

            entity.HasOne(d => d.Reporter).WithMany(p => p.ProblemReportReporters)
                .HasForeignKey(d => d.ReporterId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("problem_report_reporter_id_d5afc666_fk_app_user_id");
        });

        modelBuilder.Entity<Proposal>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("proposal_pkey");

            entity.ToTable("proposal");

            entity.HasIndex(e => e.CorrectedById, "proposal_corrected_by_id_43a141fe");

            entity.HasIndex(e => new { e.ProposedByApiKeyId, e.IdempotencyKey }, "proposal_idempotency_per_key")
                .IsUnique()
                .HasFilter("((idempotency_key IS NOT NULL) AND (proposed_by_api_key_id IS NOT NULL))");

            entity.HasIndex(e => new { e.ProposedByUserId, e.IdempotencyKey }, "proposal_idempotency_per_user")
                .IsUnique()
                .HasFilter("((idempotency_key IS NOT NULL) AND (proposed_by_user_id IS NOT NULL))");

            entity.HasIndex(e => e.ProposedByAgentId, "proposal_proposed_by_agent_id_62daab29");

            entity.HasIndex(e => e.ProposedByApiKeyId, "proposal_proposed_by_api_key_id_20ffe0b4");

            entity.HasIndex(e => e.ProposedByUserId, "proposal_proposed_by_user_id_816009f8");

            entity.HasIndex(e => new { e.Status, e.CreatedAt }, "proposal_queue_idx");

            entity.HasIndex(e => e.ReviewedByAgentId, "proposal_reviewed_by_agent_id_4f8dd6a9");

            entity.HasIndex(e => e.ReviewedByApiKeyId, "proposal_reviewed_by_api_key_id_78e791a7");

            entity.HasIndex(e => e.ReviewedById, "proposal_reviewed_by_id_65814c56");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AgentRunId).HasColumnName("agent_run_id");
            entity.Property(e => e.AppliedAt).HasColumnName("applied_at");
            entity.Property(e => e.ChangeId).HasColumnName("change_id");
            entity.Property(e => e.CorrectedAt).HasColumnName("corrected_at");
            entity.Property(e => e.CorrectedById).HasColumnName("corrected_by_id");
            entity.Property(e => e.CorrectedPayload)
                .HasColumnType("jsonb")
                .HasColumnName("corrected_payload");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.EffectiveFrom).HasColumnName("effective_from");
            entity.Property(e => e.FieldSources)
                .HasColumnType("jsonb")
                .HasColumnName("field_sources");
            entity.Property(e => e.IdempotencyKey)
                .HasMaxLength(200)
                .HasColumnName("idempotency_key");
            entity.Property(e => e.IsBatch).HasColumnName("is_batch");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.Model)
                .HasMaxLength(200)
                .HasColumnName("model");
            entity.Property(e => e.Origin)
                .HasMaxLength(16)
                .HasColumnName("origin");
            entity.Property(e => e.Payload)
                .HasColumnType("jsonb")
                .HasColumnName("payload");
            entity.Property(e => e.Private).HasColumnName("private");
            entity.Property(e => e.ProposedByAgentId).HasColumnName("proposed_by_agent_id");
            entity.Property(e => e.ProposedByApiKeyId).HasColumnName("proposed_by_api_key_id");
            entity.Property(e => e.ProposedByUserId).HasColumnName("proposed_by_user_id");
            entity.Property(e => e.RejectionCode)
                .HasMaxLength(64)
                .HasColumnName("rejection_code");
            entity.Property(e => e.ReviewNote).HasColumnName("review_note");
            entity.Property(e => e.ReviewedAt).HasColumnName("reviewed_at");
            entity.Property(e => e.ReviewedByAgentId).HasColumnName("reviewed_by_agent_id");
            entity.Property(e => e.ReviewedByApiKeyId).HasColumnName("reviewed_by_api_key_id");
            entity.Property(e => e.ReviewedById).HasColumnName("reviewed_by_id");
            entity.Property(e => e.RiskFlags)
                .HasColumnType("character varying(40)[]")
                .HasColumnName("risk_flags");
            entity.Property(e => e.RowCount).HasColumnName("row_count");
            entity.Property(e => e.SourceLabel)
                .HasMaxLength(500)
                .HasColumnName("source_label");
            entity.Property(e => e.SourceUrl)
                .HasMaxLength(2000)
                .HasColumnName("source_url");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.TargetId).HasColumnName("target_id");
            entity.Property(e => e.TargetType)
                .HasMaxLength(64)
                .HasColumnName("target_type");
            entity.Property(e => e.Title)
                .HasMaxLength(500)
                .HasColumnName("title");

            entity.HasOne(d => d.CorrectedBy).WithMany(p => p.ProposalCorrectedBies)
                .HasForeignKey(d => d.CorrectedById)
                .HasConstraintName("proposal_corrected_by_id_43a141fe_fk_app_user_id");

            entity.HasOne(d => d.ProposedByAgent).WithMany(p => p.ProposalProposedByAgents)
                .HasForeignKey(d => d.ProposedByAgentId)
                .HasConstraintName("proposal_proposed_by_agent_id_62daab29_fk_agent_id");

            entity.HasOne(d => d.ProposedByUser).WithMany(p => p.ProposalProposedByUsers)
                .HasForeignKey(d => d.ProposedByUserId)
                .HasConstraintName("proposal_proposed_by_user_id_816009f8_fk_app_user_id");

            entity.HasOne(d => d.ReviewedByAgent).WithMany(p => p.ProposalReviewedByAgents)
                .HasForeignKey(d => d.ReviewedByAgentId)
                .HasConstraintName("proposal_reviewed_by_agent_id_4f8dd6a9_fk_agent_id");

            entity.HasOne(d => d.ReviewedBy).WithMany(p => p.ProposalReviewedBies)
                .HasForeignKey(d => d.ReviewedById)
                .HasConstraintName("proposal_reviewed_by_id_65814c56_fk_app_user_id");
        });

        modelBuilder.Entity<ProposalBatchRow>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("proposal_batch_row_pkey");

            entity.ToTable("proposal_batch_row");

            entity.HasIndex(e => e.DecidedById, "proposal_batch_row_decided_by_id_749f8fe5");

            entity.HasIndex(e => e.ProposalId, "proposal_batch_row_proposal_id_9a9d48da");

            entity.HasIndex(e => e.RejectionReasonId, "proposal_batch_row_rejection_reason_id_ab0b0f5c");

            entity.HasIndex(e => new { e.ProposalId, e.SubjectType, e.SubjectId }, "proposal_batch_row_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.After)
                .HasColumnType("jsonb")
                .HasColumnName("after");
            entity.Property(e => e.Before)
                .HasColumnType("jsonb")
                .HasColumnName("before");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.DecidedAt).HasColumnName("decided_at");
            entity.Property(e => e.DecidedById).HasColumnName("decided_by_id");
            entity.Property(e => e.Decision)
                .HasMaxLength(16)
                .HasColumnName("decision");
            entity.Property(e => e.ProposalId).HasColumnName("proposal_id");
            entity.Property(e => e.RejectionReasonId).HasColumnName("rejection_reason_id");
            entity.Property(e => e.SubjectId).HasColumnName("subject_id");
            entity.Property(e => e.SubjectType)
                .HasMaxLength(64)
                .HasColumnName("subject_type");

            entity.HasOne(d => d.DecidedBy).WithMany(p => p.ProposalBatchRows)
                .HasForeignKey(d => d.DecidedById)
                .HasConstraintName("proposal_batch_row_decided_by_id_749f8fe5_fk_app_user_id");

            entity.HasOne(d => d.Proposal).WithMany(p => p.ProposalBatchRows)
                .HasForeignKey(d => d.ProposalId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("proposal_batch_row_proposal_id_9a9d48da_fk_proposal_id");

            entity.HasOne(d => d.RejectionReason).WithMany(p => p.ProposalBatchRows)
                .HasForeignKey(d => d.RejectionReasonId)
                .HasConstraintName("proposal_batch_row_rejection_reason_id_ab0b0f5c_fk_rejection");
        });

        modelBuilder.Entity<Provision>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("provision_pkey");

            entity.ToTable("provision");

            entity.HasIndex(e => e.InstrumentId, "provision_instrument_id_24b126ac");

            entity.HasIndex(e => new { e.InstrumentId, e.SortOrder }, "provision_instrument_idx");

            entity.HasIndex(e => e.KindId, "provision_kind_id_93249930");

            entity.HasIndex(e => e.ParentId, "provision_parent_id_f495156e");

            entity.HasIndex(e => e.StableKey, "provision_stable_key_d9ba1e5c_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.StableKey, "provision_stable_key_key").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Heading).HasColumnName("heading");
            entity.Property(e => e.InstrumentId).HasColumnName("instrument_id");
            entity.Property(e => e.KindId).HasColumnName("kind_id");
            entity.Property(e => e.ParentId).HasColumnName("parent_id");
            entity.Property(e => e.Path)
                .HasMaxLength(500)
                .HasColumnName("path");
            entity.Property(e => e.RefLabel)
                .HasMaxLength(200)
                .HasColumnName("ref_label");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.StableKey)
                .HasMaxLength(200)
                .HasColumnName("stable_key");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");

            entity.HasOne(d => d.Instrument).WithMany(p => p.Provisions)
                .HasForeignKey(d => d.InstrumentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("provision_instrument_id_24b126ac_fk_instrument_id");

            entity.HasOne(d => d.Kind).WithMany(p => p.Provisions)
                .HasForeignKey(d => d.KindId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("provision_kind_id_93249930_fk_provision_kind_id");

            entity.HasOne(d => d.Parent).WithMany(p => p.InverseParent)
                .HasForeignKey(d => d.ParentId)
                .HasConstraintName("provision_parent_id_f495156e_fk_provision_id");
        });

        modelBuilder.Entity<ProvisionKind>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("provision_kind_pkey");

            entity.ToTable("provision_kind");

            entity.HasIndex(e => e.AppliedByProposalId, "provision_kind_applied_by_proposal_id_33f61302");

            entity.HasIndex(e => e.JurisdictionId, "provision_kind_jurisdiction_id_9bf19856");

            entity.HasIndex(e => e.Key, "provision_kind_key_e378f2cc");

            entity.HasIndex(e => e.Key, "provision_kind_key_e378f2cc_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "provision_kind_key_unique").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "provision_kind_verified_by_agent_id_fb2208b4");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.JurisdictionId).HasColumnName("jurisdiction_id");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.ProvisionKinds)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("provision_kind_applied_by_proposal_id_33f61302_fk_proposal_id");

            entity.HasOne(d => d.Jurisdiction).WithMany(p => p.ProvisionKinds)
                .HasForeignKey(d => d.JurisdictionId)
                .HasConstraintName("provision_kind_jurisdiction_id_9bf19856_fk_jurisdiction_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.ProvisionKinds)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("provision_kind_verified_by_agent_id_fb2208b4_fk_agent_id");
        });

        modelBuilder.Entity<ProvisionKindLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("provision_kind_label_pkey");

            entity.ToTable("provision_kind_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "provision_kind_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "provision_kind_label_vocabulary_id_183948dd");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.ProvisionKindLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("provision_kind_label_vocabulary_id_183948dd_fk_provision");
        });

        modelBuilder.Entity<ProvisionText>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("provision_text_pkey");

            entity.ToTable("provision_text");

            entity.HasIndex(e => e.LanguageId, "provision_text_language_id_4cbb0da4");

            entity.HasIndex(e => e.LanguageId, "provision_text_language_id_4cbb0da4_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => new { e.VersionId, e.LanguageId }, "provision_text_language_unique").IsUnique();

            entity.HasIndex(e => e.VersionId, "provision_text_one_original")
                .IsUnique()
                .HasFilter("is_original");

            entity.HasIndex(e => e.VersionId, "provision_text_version_id_dcbd7d99");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.LanguageId)
                .HasMaxLength(8)
                .HasColumnName("language_id");
            entity.Property(e => e.Text).HasColumnName("text");
            entity.Property(e => e.VersionId).HasColumnName("version_id");

            entity.HasOne(d => d.Language).WithMany(p => p.ProvisionTexts)
                .HasPrincipalKey(p => p.Key)
                .HasForeignKey(d => d.LanguageId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("provision_text_language_id_4cbb0da4_fk_language_key");

            entity.HasOne(d => d.Version).WithOne(p => p.ProvisionText)
                .HasForeignKey<ProvisionText>(d => d.VersionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("provision_text_version_id_dcbd7d99_fk_provision_version_id");
        });

        modelBuilder.Entity<ProvisionVersion>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("provision_version_pkey");

            entity.ToTable("provision_version");

            entity.HasIndex(e => e.AppliedByProposalId, "provision_version_applied_by_proposal_id_a4aa85b3");

            entity.HasIndex(e => new { e.ProvisionId, e.EffectiveFrom }, "provision_version_asof_idx");

            entity.HasIndex(e => e.ProvisionId, "provision_version_provision_id_49e7763f");

            entity.HasIndex(e => new { e.ProvisionId, e.VersionNumber }, "provision_version_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.EffectiveFrom).HasColumnName("effective_from");
            entity.Property(e => e.EffectiveFromPrecision)
                .HasMaxLength(8)
                .HasColumnName("effective_from_precision");
            entity.Property(e => e.EffectiveTo).HasColumnName("effective_to");
            entity.Property(e => e.EffectiveToPrecision)
                .HasMaxLength(8)
                .HasColumnName("effective_to_precision");
            entity.Property(e => e.ProvisionId).HasColumnName("provision_id");
            entity.Property(e => e.TransitionalNote).HasColumnName("transitional_note");
            entity.Property(e => e.VersionNumber).HasColumnName("version_number");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.ProvisionVersions)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("provision_version_applied_by_proposal__a4aa85b3_fk_proposal_");

            entity.HasOne(d => d.Provision).WithMany(p => p.ProvisionVersions)
                .HasForeignKey(d => d.ProvisionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("provision_version_provision_id_49e7763f_fk_provision_id");
        });

        modelBuilder.Entity<RecurringDuty>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("recurring_duty_pkey");

            entity.ToTable("recurring_duty");

            entity.HasIndex(e => e.AppliedByProposalId, "recurring_duty_applied_by_proposal_id_3b184f7f");

            entity.HasIndex(e => e.ApprovedById, "recurring_duty_approved_by_id_a20fffc5");

            entity.HasIndex(e => e.CreatedByAgentId, "recurring_duty_created_by_agent_id_4d020309");

            entity.HasIndex(e => e.ObligationId, "recurring_duty_obligation_id_feaa14ce");

            entity.HasIndex(e => e.RecipientAuthorityId, "recurring_duty_recipient_authority_id_443280fe");

            entity.HasIndex(e => e.VerifiedByAgentId, "recurring_duty_verified_by_agent_id_94f1be55");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.ApprovedAt).HasColumnName("approved_at");
            entity.Property(e => e.ApprovedById).HasColumnName("approved_by_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.CreatedByAgentId).HasColumnName("created_by_agent_id");
            entity.Property(e => e.CreatedOrigin)
                .HasMaxLength(16)
                .HasColumnName("created_origin");
            entity.Property(e => e.DueRuleNote).HasColumnName("due_rule_note");
            entity.Property(e => e.LeadDays).HasColumnName("lead_days");
            entity.Property(e => e.ObligationId).HasColumnName("obligation_id");
            entity.Property(e => e.RecipientAuthorityId).HasColumnName("recipient_authority_id");
            entity.Property(e => e.RecurrenceRule)
                .HasMaxLength(500)
                .HasColumnName("recurrence_rule");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.Title)
                .HasMaxLength(300)
                .HasColumnName("title");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.RecurringDuties)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("recurring_duty_applied_by_proposal_id_3b184f7f_fk_proposal_id");

            entity.HasOne(d => d.ApprovedBy).WithMany(p => p.RecurringDuties)
                .HasForeignKey(d => d.ApprovedById)
                .HasConstraintName("recurring_duty_approved_by_id_a20fffc5_fk_app_user_id");

            entity.HasOne(d => d.CreatedByAgent).WithMany(p => p.RecurringDutyCreatedByAgents)
                .HasForeignKey(d => d.CreatedByAgentId)
                .HasConstraintName("recurring_duty_created_by_agent_id_4d020309_fk_agent_id");

            entity.HasOne(d => d.Obligation).WithMany(p => p.RecurringDuties)
                .HasForeignKey(d => d.ObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("recurring_duty_obligation_id_feaa14ce_fk_obligation_id");

            entity.HasOne(d => d.RecipientAuthority).WithMany(p => p.RecurringDuties)
                .HasForeignKey(d => d.RecipientAuthorityId)
                .HasConstraintName("recurring_duty_recipient_authority_id_443280fe_fk_authority_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.RecurringDutyVerifiedByAgents)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("recurring_duty_verified_by_agent_id_94f1be55_fk_agent_id");
        });

        modelBuilder.Entity<RegisterEntry>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("register_entry_pkey");

            entity.ToTable("register_entry");

            entity.HasIndex(e => e.AuthorityId, "register_entry_authority_id_291b8ee7");

            entity.HasIndex(e => e.OrgUnitId, "register_entry_org_unit_id_41756793");

            entity.HasIndex(e => new { e.OrgUnitId, e.AuthorityId }, "register_entry_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AuthorityId).HasColumnName("authority_id");
            entity.Property(e => e.ChangedAt).HasColumnName("changed_at");
            entity.Property(e => e.Facts)
                .HasColumnType("jsonb")
                .HasColumnName("facts");
            entity.Property(e => e.OrgUnitId).HasColumnName("org_unit_id");
            entity.Property(e => e.ReadAt).HasColumnName("read_at");
            entity.Property(e => e.SourceUrl)
                .HasMaxLength(500)
                .HasColumnName("source_url");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.Authority).WithMany(p => p.RegisterEntries)
                .HasForeignKey(d => d.AuthorityId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("register_entry_authority_id_291b8ee7_fk_authority_id");

            entity.HasOne(d => d.OrgUnit).WithMany(p => p.RegisterEntries)
                .HasForeignKey(d => d.OrgUnitId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("register_entry_org_unit_id_41756793_fk_org_unit_id");
        });

        modelBuilder.Entity<RegisterLookup>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("register_lookup_pkey");

            entity.ToTable("register_lookup");

            entity.HasIndex(e => e.RequestedById, "register_lookup_requested_by_id_75e363bd");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.Error)
                .HasMaxLength(40)
                .HasColumnName("error");
            entity.Property(e => e.Query)
                .HasMaxLength(40)
                .HasColumnName("query");
            entity.Property(e => e.RequestedById).HasColumnName("requested_by_id");
            entity.Property(e => e.Result)
                .HasColumnType("jsonb")
                .HasColumnName("result");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");

            entity.HasOne(d => d.RequestedBy).WithMany(p => p.RegisterLookups)
                .HasForeignKey(d => d.RequestedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("register_lookup_requested_by_id_75e363bd_fk_app_user_id");

            entity.HasOne(d => d.RequestedByNavigation).WithMany(p => p.RegisterLookups)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.RequestedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("register_lookup_requested_by_id_same_tenant");
        });

        modelBuilder.Entity<RegulatoryChange>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("regulatory_change_pkey");

            entity.ToTable("regulatory_change");

            entity.HasIndex(e => e.AgentRunId, "regulatory_change_agent_run_id_d5bc6fd5");

            entity.HasIndex(e => e.AuthorityId, "regulatory_change_authority_id_b43ca910");

            entity.HasIndex(e => e.ChangeTypeConfirmedByAgentId, "regulatory_change_change_type_confirmed_by_agent_id_c49b1c6c");

            entity.HasIndex(e => e.ChangeTypeConfirmedByApiKeyId, "regulatory_change_change_type_confirmed_by_api_key_id_bba3e1fe");

            entity.HasIndex(e => e.ChangeTypeConfirmedById, "regulatory_change_change_type_confirmed_by_id_e492022d");

            entity.HasIndex(e => e.ChangeTypeId, "regulatory_change_change_type_id_dae12388");

            entity.HasIndex(e => e.ChangeTypeSuggestedByAgentId, "regulatory_change_change_type_suggested_by_agent_id_d8cbc0c1");

            entity.HasIndex(e => e.ChangeTypeSuggestedByApiKeyId, "regulatory_change_change_type_suggested_by_api_key_id_c41ec0c1");

            entity.HasIndex(e => e.ChangeTypeSuggestedById, "regulatory_change_change_type_suggested_by_id_b4ad03c2");

            entity.HasIndex(e => e.KeyDate, "regulatory_change_key_date_idx").HasFilter("((status)::text = 'active'::text)");

            entity.HasIndex(e => e.StableKey, "regulatory_change_stable_key_d7656c2e_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.StableKey, "regulatory_change_stable_key_key").IsUnique();

            entity.HasIndex(e => e.SuggestedUrgencyId, "regulatory_change_suggested_urgency_id_b204d8ce");

            entity.HasIndex(e => e.SupersededById, "regulatory_change_superseded_by_id_c383defa");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AgentRunId).HasColumnName("agent_run_id");
            entity.Property(e => e.AuthorityId).HasColumnName("authority_id");
            entity.Property(e => e.AuthorityLabel)
                .HasMaxLength(200)
                .HasColumnName("authority_label");
            entity.Property(e => e.ChangeTypeConfidence)
                .HasPrecision(4, 3)
                .HasColumnName("change_type_confidence");
            entity.Property(e => e.ChangeTypeConfirmedAt).HasColumnName("change_type_confirmed_at");
            entity.Property(e => e.ChangeTypeConfirmedByAgentId).HasColumnName("change_type_confirmed_by_agent_id");
            entity.Property(e => e.ChangeTypeConfirmedByApiKeyId).HasColumnName("change_type_confirmed_by_api_key_id");
            entity.Property(e => e.ChangeTypeConfirmedById).HasColumnName("change_type_confirmed_by_id");
            entity.Property(e => e.ChangeTypeId).HasColumnName("change_type_id");
            entity.Property(e => e.ChangeTypeSuggested).HasColumnName("change_type_suggested");
            entity.Property(e => e.ChangeTypeSuggestedByAgentId).HasColumnName("change_type_suggested_by_agent_id");
            entity.Property(e => e.ChangeTypeSuggestedByApiKeyId).HasColumnName("change_type_suggested_by_api_key_id");
            entity.Property(e => e.ChangeTypeSuggestedById).HasColumnName("change_type_suggested_by_id");
            entity.Property(e => e.FirstSeenAt).HasColumnName("first_seen_at");
            entity.Property(e => e.KeyDate).HasColumnName("key_date");
            entity.Property(e => e.KeyDateLabel)
                .HasMaxLength(200)
                .HasColumnName("key_date_label");
            entity.Property(e => e.KeyDatePrecision)
                .HasMaxLength(8)
                .HasColumnName("key_date_precision");
            entity.Property(e => e.Model)
                .HasMaxLength(200)
                .HasColumnName("model");
            entity.Property(e => e.Origin)
                .HasMaxLength(16)
                .HasColumnName("origin");
            entity.Property(e => e.PublishedOn).HasColumnName("published_on");
            entity.Property(e => e.PublishedPrecision)
                .HasMaxLength(8)
                .HasColumnName("published_precision");
            entity.Property(e => e.RecurrenceRule)
                .HasMaxLength(500)
                .HasColumnName("recurrence_rule");
            entity.Property(e => e.SoWhatDraft).HasColumnName("so_what_draft");
            entity.Property(e => e.SourceLabel)
                .HasMaxLength(500)
                .HasColumnName("source_label");
            entity.Property(e => e.SourceUrl)
                .HasMaxLength(2000)
                .HasColumnName("source_url");
            entity.Property(e => e.StableKey)
                .HasMaxLength(120)
                .HasColumnName("stable_key");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.SuggestedUrgencyId).HasColumnName("suggested_urgency_id");
            entity.Property(e => e.Summary).HasColumnName("summary");
            entity.Property(e => e.SupersededById).HasColumnName("superseded_by_id");
            entity.Property(e => e.Title)
                .HasMaxLength(500)
                .HasColumnName("title");

            entity.HasOne(d => d.AgentRun).WithMany(p => p.RegulatoryChanges)
                .HasForeignKey(d => d.AgentRunId)
                .HasConstraintName("regulatory_change_agent_run_id_d5bc6fd5_fk_agent_run_id");

            entity.HasOne(d => d.Authority).WithMany(p => p.RegulatoryChanges)
                .HasForeignKey(d => d.AuthorityId)
                .HasConstraintName("regulatory_change_authority_id_b43ca910_fk_authority_id");

            entity.HasOne(d => d.ChangeTypeConfirmedByAgent).WithMany(p => p.RegulatoryChangeChangeTypeConfirmedByAgents)
                .HasForeignKey(d => d.ChangeTypeConfirmedByAgentId)
                .HasConstraintName("regulatory_change_change_type_confirme_c49b1c6c_fk_agent_id");

            entity.HasOne(d => d.ChangeTypeConfirmedBy).WithMany(p => p.RegulatoryChangeChangeTypeConfirmedBies)
                .HasForeignKey(d => d.ChangeTypeConfirmedById)
                .HasConstraintName("regulatory_change_change_type_confirme_e492022d_fk_app_user_");

            entity.HasOne(d => d.ChangeType).WithMany(p => p.RegulatoryChanges)
                .HasForeignKey(d => d.ChangeTypeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("regulatory_change_change_type_id_dae12388_fk_change_type_id");

            entity.HasOne(d => d.ChangeTypeSuggestedByAgent).WithMany(p => p.RegulatoryChangeChangeTypeSuggestedByAgents)
                .HasForeignKey(d => d.ChangeTypeSuggestedByAgentId)
                .HasConstraintName("regulatory_change_change_type_suggeste_d8cbc0c1_fk_agent_id");

            entity.HasOne(d => d.ChangeTypeSuggestedBy).WithMany(p => p.RegulatoryChangeChangeTypeSuggestedBies)
                .HasForeignKey(d => d.ChangeTypeSuggestedById)
                .HasConstraintName("regulatory_change_change_type_suggeste_b4ad03c2_fk_app_user_");

            entity.HasOne(d => d.SuggestedUrgency).WithMany(p => p.RegulatoryChanges)
                .HasForeignKey(d => d.SuggestedUrgencyId)
                .HasConstraintName("regulatory_change_suggested_urgency_id_b204d8ce_fk_urgency_id");

            entity.HasOne(d => d.SupersededBy).WithMany(p => p.InverseSupersededBy)
                .HasForeignKey(d => d.SupersededById)
                .HasConstraintName("regulatory_change_superseded_by_id_c383defa_fk_regulator");
        });

        modelBuilder.Entity<RejectionReason>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("rejection_reason_pkey");

            entity.ToTable("rejection_reason");

            entity.HasIndex(e => e.AppliedByProposalId, "rejection_reason_applied_by_proposal_id_655de8d4");

            entity.HasIndex(e => e.Key, "rejection_reason_key_e2c0764b");

            entity.HasIndex(e => e.Key, "rejection_reason_key_e2c0764b_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "rejection_reason_key_unique").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "rejection_reason_verified_by_agent_id_32d6f519");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.RejectionReasons)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("rejection_reason_applied_by_proposal_id_655de8d4_fk_proposal_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.RejectionReasons)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("rejection_reason_verified_by_agent_id_32d6f519_fk_agent_id");
        });

        modelBuilder.Entity<RejectionReasonLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("rejection_reason_label_pkey");

            entity.ToTable("rejection_reason_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "rejection_reason_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "rejection_reason_label_vocabulary_id_7f03f5ea");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.RejectionReasonLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("rejection_reason_lab_vocabulary_id_7f03f5ea_fk_rejection");
        });

        modelBuilder.Entity<RelationType>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("relation_type_pkey");

            entity.ToTable("relation_type");

            entity.HasIndex(e => e.AppliedByProposalId, "relation_type_applied_by_proposal_id_8824d1bd");

            entity.HasIndex(e => e.Key, "relation_type_key_917e88a8");

            entity.HasIndex(e => e.Key, "relation_type_key_917e88a8_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "relation_type_key_unique").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "relation_type_verified_by_agent_id_2643f9be");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.RelationTypes)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("relation_type_applied_by_proposal_id_8824d1bd_fk_proposal_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.RelationTypes)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("relation_type_verified_by_agent_id_2643f9be_fk_agent_id");
        });

        modelBuilder.Entity<RelationTypeLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("relation_type_label_pkey");

            entity.ToTable("relation_type_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "relation_type_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "relation_type_label_vocabulary_id_b6dd62fc");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.RelationTypeLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("relation_type_label_vocabulary_id_b6dd62fc_fk_relation_type_id");
        });

        modelBuilder.Entity<ResearchRequest>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("research_request_pkey");

            entity.ToTable("research_request");

            entity.HasIndex(e => e.ScopeItemId, "research_request_one_per_scope_item")
                .IsUnique()
                .HasFilter("(scope_item_id IS NOT NULL)");

            entity.HasIndex(e => e.RequestedById, "research_request_requested_by_id_8a9069c2");

            entity.HasIndex(e => e.ScopeItemId, "research_request_scope_item_id_44594bdc");

            entity.HasIndex(e => e.SourceId, "research_request_source_id_71d43e19");

            entity.HasIndex(e => e.TenantAgentId, "research_request_tenant_agent_id_17ddd216");

            entity.HasIndex(e => e.CreatedAt, "research_request_tenant_idx").IsDescending();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.BatchProposalId).HasColumnName("batch_proposal_id");
            entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.FetchedText).HasColumnName("fetched_text");
            entity.Property(e => e.Kind)
                .HasMaxLength(16)
                .HasColumnName("kind");
            entity.Property(e => e.RequestedById).HasColumnName("requested_by_id");
            entity.Property(e => e.ResultSummary).HasColumnName("result_summary");
            entity.Property(e => e.RiskFlags)
                .HasColumnType("character varying(40)[]")
                .HasColumnName("risk_flags");
            entity.Property(e => e.ScopeItemId).HasColumnName("scope_item_id");
            entity.Property(e => e.SourceId).HasColumnName("source_id");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.TenantAgentId).HasColumnName("tenant_agent_id");
            entity.Property(e => e.Topic).HasColumnName("topic");
            entity.Property(e => e.Url)
                .HasMaxLength(2000)
                .HasColumnName("url");

            entity.HasOne(d => d.RequestedBy).WithMany(p => p.ResearchRequests)
                .HasForeignKey(d => d.RequestedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("research_request_requested_by_id_8a9069c2_fk_app_user_id");

            entity.HasOne(d => d.ScopeItem).WithOne(p => p.ResearchRequest)
                .HasForeignKey<ResearchRequest>(d => d.ScopeItemId)
                .HasConstraintName("research_request_scope_item_id_44594bdc_fk_scope_item_id");

            entity.HasOne(d => d.Source).WithMany(p => p.ResearchRequests)
                .HasForeignKey(d => d.SourceId)
                .HasConstraintName("research_request_source_id_71d43e19_fk_source_id");

            entity.HasOne(d => d.TenantAgent).WithMany(p => p.ResearchRequests)
                .HasForeignKey(d => d.TenantAgentId)
                .HasConstraintName("research_request_tenant_agent_id_17ddd216_fk_tenant_agent_id");
        });

        modelBuilder.Entity<RiskAcceptanceReason>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("risk_acceptance_reason_pkey");

            entity.ToTable("risk_acceptance_reason");

            entity.HasIndex(e => e.Key, "risk_acceptance_reason_key_5e6dda6a");

            entity.HasIndex(e => e.Key, "risk_acceptance_reason_key_5e6dda6a_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "risk_acceptance_reason_key_unique").IsUnique();

            entity.HasIndex(e => e.Id, "risk_acceptance_reason_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<RiskAcceptanceReasonLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("risk_acceptance_reason_label_pkey");

            entity.ToTable("risk_acceptance_reason_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "risk_acceptance_reason_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "risk_acceptance_reason_label_vocabulary_id_4e112ac3");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.RiskAcceptanceReasonLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("risk_acceptance_reas_vocabulary_id_4e112ac3_fk_risk_acce");
        });

        modelBuilder.Entity<RiskRating>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("risk_rating_pkey");

            entity.ToTable("risk_rating");

            entity.HasIndex(e => e.Key, "risk_rating_key_59556b97");

            entity.HasIndex(e => e.Key, "risk_rating_key_59556b97_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "risk_rating_key_unique").IsUnique();

            entity.HasIndex(e => e.Id, "risk_rating_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.Ordinal).HasColumnName("ordinal");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<RiskRatingLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("risk_rating_label_pkey");

            entity.ToTable("risk_rating_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "risk_rating_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "risk_rating_label_vocabulary_id_298328c3");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.RiskRatingLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("risk_rating_label_vocabulary_id_298328c3_fk_risk_rating_id");
        });

        modelBuilder.Entity<ScopeItem>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("scope_item_pkey");

            entity.ToTable("scope_item");

            entity.HasIndex(e => e.JurisdictionId, "scope_item_jurisdiction_id_5cec0a37");

            entity.HasIndex(e => e.Key, "scope_item_key_6d4f5a1a");

            entity.HasIndex(e => e.Key, "scope_item_key_6d4f5a1a_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "scope_item_key_unique").IsUnique();

            entity.HasIndex(e => e.RegimeTermId, "scope_item_regime_term_id_15507577");

            entity.HasIndex(e => e.Id, "scope_item_tenant_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.JurisdictionId).HasColumnName("jurisdiction_id");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Name)
                .HasMaxLength(200)
                .HasColumnName("name");
            entity.Property(e => e.OfficialReference)
                .HasMaxLength(200)
                .HasColumnName("official_reference");
            entity.Property(e => e.RegimeTermId).HasColumnName("regime_term_id");
            entity.Property(e => e.SourceUrl)
                .HasMaxLength(2000)
                .HasColumnName("source_url");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");

            entity.HasOne(d => d.Jurisdiction).WithMany(p => p.ScopeItems)
                .HasForeignKey(d => d.JurisdictionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("scope_item_jurisdiction_id_5cec0a37_fk_jurisdiction_id");

            entity.HasOne(d => d.RegimeTerm).WithMany(p => p.ScopeItems)
                .HasForeignKey(d => d.RegimeTermId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("scope_item_regime_term_id_15507577_fk_taxonomy_term_id");
        });

        modelBuilder.Entity<SearchChunk>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("search_chunk_pkey");

            entity.ToTable("search_chunk");

            entity.HasIndex(e => e.Embedding, "search_chunk_embedding_idx")
                .HasMethod("hnsw")
                .HasOperators(new[] { "vector_cosine_ops" })
                .HasAnnotation("Npgsql:StorageParameter:ef_construction", "64")
                .HasAnnotation("Npgsql:StorageParameter:m", "16");

            entity.HasIndex(e => e.Lang, "search_chunk_lang_bb93edac");

            entity.HasIndex(e => e.Lang, "search_chunk_lang_bb93edac_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => new { e.SourceType, e.SourceId, e.Lang }, "search_chunk_source_unique").IsUnique();

            entity.HasIndex(e => e.Tsv, "search_chunk_tsv_idx").HasMethod("gin");

            entity.HasIndex(e => new { e.ValidFrom, e.ValidTo }, "search_chunk_validity_idx");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Body).HasColumnName("body");
            entity.Property(e => e.EmbeddedAt).HasColumnName("embedded_at");
            entity.Property(e => e.Embedding)
                .HasMaxLength(1024)
                .HasColumnName("embedding");
            entity.Property(e => e.EmbeddingModel)
                .HasMaxLength(120)
                .HasColumnName("embedding_model");
            entity.Property(e => e.EmbeddingVersion)
                .HasMaxLength(40)
                .HasColumnName("embedding_version");
            entity.Property(e => e.HierarchyPath).HasColumnName("hierarchy_path");
            entity.Property(e => e.Lang)
                .HasMaxLength(8)
                .HasColumnName("lang");
            entity.Property(e => e.Metadata)
                .HasColumnType("jsonb")
                .HasColumnName("metadata");
            entity.Property(e => e.Private).HasColumnName("private");
            entity.Property(e => e.SourceId).HasColumnName("source_id");
            entity.Property(e => e.SourceType)
                .HasMaxLength(20)
                .HasColumnName("source_type");
            entity.Property(e => e.Title).HasColumnName("title");
            entity.Property(e => e.Tsv)
                .HasComputedColumnSql("\nCASE\n    WHEN ((lang)::text = 'en'::text) THEN (setweight(to_tsvector('english'::regconfig, COALESCE(title, ''::text)), 'A'::\"char\") || setweight(to_tsvector('english'::regconfig, COALESCE(body, ''::text)), 'B'::\"char\"))\n    WHEN ((lang)::text = 'sv'::text) THEN (setweight(to_tsvector('swedish'::regconfig, COALESCE(title, ''::text)), 'A'::\"char\") || setweight(to_tsvector('swedish'::regconfig, COALESCE(body, ''::text)), 'B'::\"char\"))\n    WHEN ((lang)::text = 'da'::text) THEN (setweight(to_tsvector('danish'::regconfig, COALESCE(title, ''::text)), 'A'::\"char\") || setweight(to_tsvector('danish'::regconfig, COALESCE(body, ''::text)), 'B'::\"char\"))\n    WHEN ((lang)::text = 'nb'::text) THEN (setweight(to_tsvector('norwegian'::regconfig, COALESCE(title, ''::text)), 'A'::\"char\") || setweight(to_tsvector('norwegian'::regconfig, COALESCE(body, ''::text)), 'B'::\"char\"))\n    WHEN ((lang)::text = 'fi'::text) THEN (setweight(to_tsvector('finnish'::regconfig, COALESCE(title, ''::text)), 'A'::\"char\") || setweight(to_tsvector('finnish'::regconfig, COALESCE(body, ''::text)), 'B'::\"char\"))\n    WHEN ((lang)::text = 'et'::text) THEN (setweight(to_tsvector('simple'::regconfig, COALESCE(title, ''::text)), 'A'::\"char\") || setweight(to_tsvector('simple'::regconfig, COALESCE(body, ''::text)), 'B'::\"char\"))\n    WHEN ((lang)::text = 'lv'::text) THEN (setweight(to_tsvector('simple'::regconfig, COALESCE(title, ''::text)), 'A'::\"char\") || setweight(to_tsvector('simple'::regconfig, COALESCE(body, ''::text)), 'B'::\"char\"))\n    WHEN ((lang)::text = 'lt'::text) THEN (setweight(to_tsvector('lithuanian'::regconfig, COALESCE(title, ''::text)), 'A'::\"char\") || setweight(to_tsvector('lithuanian'::regconfig, COALESCE(body, ''::text)), 'B'::\"char\"))\n    WHEN ((lang)::text = 'de'::text) THEN (setweight(to_tsvector('german'::regconfig, COALESCE(title, ''::text)), 'A'::\"char\") || setweight(to_tsvector('german'::regconfig, COALESCE(body, ''::text)), 'B'::\"char\"))\n    WHEN ((lang)::text = 'nl'::text) THEN (setweight(to_tsvector('dutch'::regconfig, COALESCE(title, ''::text)), 'A'::\"char\") || setweight(to_tsvector('dutch'::regconfig, COALESCE(body, ''::text)), 'B'::\"char\"))\n    ELSE (setweight(to_tsvector('english'::regconfig, COALESCE(title, ''::text)), 'A'::\"char\") || setweight(to_tsvector('english'::regconfig, COALESCE(body, ''::text)), 'B'::\"char\"))\nEND", true)
                .HasColumnName("tsv");
            entity.Property(e => e.ValidFrom).HasColumnName("valid_from");
            entity.Property(e => e.ValidTo).HasColumnName("valid_to");

            entity.HasOne(d => d.LangNavigation).WithMany(p => p.SearchChunks)
                .HasPrincipalKey(p => p.Key)
                .HasForeignKey(d => d.Lang)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("search_chunk_lang_bb93edac_fk_language_key");
        });

        modelBuilder.Entity<SecurityPolicy>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("security_policy_pkey");

            entity.ToTable("security_policy");

            entity.HasIndex(e => e.UpdatedById, "security_policy_updated_by_id_8e50e467");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AllowedAuthenticators)
                .HasColumnType("jsonb")
                .HasColumnName("allowed_authenticators");
            entity.Property(e => e.CredentialPolicy)
                .HasMaxLength(16)
                .HasColumnName("credential_policy");
            entity.Property(e => e.DeviceBoundFrom).HasColumnName("device_bound_from");
            entity.Property(e => e.SessionAbsoluteHours).HasColumnName("session_absolute_hours");
            entity.Property(e => e.SessionIdleMinutes).HasColumnName("session_idle_minutes");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.UpdatedById).HasColumnName("updated_by_id");

            entity.HasOne(d => d.UpdatedBy).WithMany(p => p.SecurityPolicies)
                .HasForeignKey(d => d.UpdatedById)
                .HasConstraintName("security_policy_updated_by_id_8e50e467_fk_app_user_id");

            entity.HasOne(d => d.UpdatedByNavigation).WithMany(p => p.SecurityPolicies)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.UpdatedById)
                .HasConstraintName("security_policy_updated_by_id_same_tenant");
        });

        modelBuilder.Entity<SoaUnit>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("soa_unit_pkey");

            entity.ToTable("soa_unit");

            entity.HasIndex(e => e.ApplicabilityDecidedById, "soa_unit_applicability_decided_by_id_d88e57ab");

            entity.HasIndex(e => e.ComplianceStatusId, "soa_unit_compliance_status_id_2d9b7ab8");

            entity.HasIndex(e => new { e.ScopeId, e.Reference }, "soa_unit_live_reference_unique")
                .IsUnique()
                .HasFilter("(removed_at IS NULL)");

            entity.HasIndex(e => e.RemovedById, "soa_unit_removed_by_id_6c926c80");

            entity.HasIndex(e => e.ScopeId, "soa_unit_scope_id_7445747d");

            entity.HasIndex(e => e.Id, "soa_unit_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Applicability)
                .HasMaxLength(16)
                .HasColumnName("applicability");
            entity.Property(e => e.ApplicabilityDecidedAt).HasColumnName("applicability_decided_at");
            entity.Property(e => e.ApplicabilityDecidedById).HasColumnName("applicability_decided_by_id");
            entity.Property(e => e.ApplicabilityReason).HasColumnName("applicability_reason");
            entity.Property(e => e.ComplianceStatusId).HasColumnName("compliance_status_id");
            entity.Property(e => e.Reference)
                .HasMaxLength(64)
                .HasColumnName("reference");
            entity.Property(e => e.RemovedAt).HasColumnName("removed_at");
            entity.Property(e => e.RemovedById).HasColumnName("removed_by_id");
            entity.Property(e => e.ScopeId).HasColumnName("scope_id");
            entity.Property(e => e.StatusNote).HasColumnName("status_note");
            entity.Property(e => e.Title)
                .HasMaxLength(300)
                .HasColumnName("title");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.ApplicabilityDecidedBy).WithMany(p => p.SoaUnitApplicabilityDecidedBies)
                .HasForeignKey(d => d.ApplicabilityDecidedById)
                .HasConstraintName("soa_unit_applicability_decided_by_id_d88e57ab_fk_app_user_id");

            entity.HasOne(d => d.ApplicabilityDecidedByNavigation).WithMany(p => p.SoaUnitApplicabilityDecidedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.ApplicabilityDecidedById)
                .HasConstraintName("soa_unit_applicability_decided_by_id_same_tenant");

            entity.HasOne(d => d.ComplianceStatus).WithMany(p => p.SoaUnits)
                .HasForeignKey(d => d.ComplianceStatusId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("soa_unit_compliance_status_id_2d9b7ab8_fk_compliance_status_id");

            entity.HasOne(d => d.RemovedBy).WithMany(p => p.SoaUnitRemovedBies)
                .HasForeignKey(d => d.RemovedById)
                .HasConstraintName("soa_unit_removed_by_id_6c926c80_fk_app_user_id");

            entity.HasOne(d => d.RemovedByNavigation).WithMany(p => p.SoaUnitRemovedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.RemovedById)
                .HasConstraintName("soa_unit_removed_by_id_same_tenant");

            entity.HasOne(d => d.Scope).WithMany(p => p.SoaUnits)
                .HasForeignKey(d => d.ScopeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("soa_unit_scope_id_7445747d_fk_tenant_obligation_scope_id");
        });

        modelBuilder.Entity<Source>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("source_pkey");

            entity.ToTable("source");

            entity.HasIndex(e => e.AuthorityId, "source_authority_id_b5f9aba9");

            entity.HasIndex(e => e.KindId, "source_kind_id_12698d87");

            entity.HasIndex(e => e.Name, "source_name_3e06ccc1_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Name, "source_name_key").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AuthorityId).HasColumnName("authority_id");
            entity.Property(e => e.CheckFrequency)
                .HasMaxLength(16)
                .HasColumnName("check_frequency");
            entity.Property(e => e.KindId).HasColumnName("kind_id");
            entity.Property(e => e.Name)
                .HasMaxLength(200)
                .HasColumnName("name");
            entity.Property(e => e.Private).HasColumnName("private");
            entity.Property(e => e.Url)
                .HasMaxLength(2000)
                .HasColumnName("url");

            entity.HasOne(d => d.Authority).WithMany(p => p.Sources)
                .HasForeignKey(d => d.AuthorityId)
                .HasConstraintName("source_authority_id_b5f9aba9_fk_authority_id");

            entity.HasOne(d => d.Kind).WithMany(p => p.Sources)
                .HasForeignKey(d => d.KindId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("source_kind_id_12698d87_fk_source_kind_id");
        });

        modelBuilder.Entity<SourceCheck>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("source_check_pkey");

            entity.ToTable("source_check");

            entity.HasIndex(e => e.AgentRunId, "source_check_agent_run_id_104fa0a7");

            entity.HasIndex(e => new { e.SourceId, e.CheckedAt }, "source_check_latest_idx").IsDescending(false, true);

            entity.HasIndex(e => e.SourceId, "source_check_source_id_d95eb4a7");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AgentRunId).HasColumnName("agent_run_id");
            entity.Property(e => e.CheckedAt).HasColumnName("checked_at");
            entity.Property(e => e.Error).HasColumnName("error");
            entity.Property(e => e.ItemsFound).HasColumnName("items_found");
            entity.Property(e => e.Kind)
                .HasMaxLength(16)
                .HasColumnName("kind");
            entity.Property(e => e.SourceId).HasColumnName("source_id");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.SubjectId).HasColumnName("subject_id");
            entity.Property(e => e.SubjectType)
                .HasMaxLength(16)
                .HasColumnName("subject_type");

            entity.HasOne(d => d.AgentRun).WithMany(p => p.SourceChecks)
                .HasForeignKey(d => d.AgentRunId)
                .HasConstraintName("source_check_agent_run_id_104fa0a7_fk_agent_run_id");

            entity.HasOne(d => d.Source).WithMany(p => p.SourceChecks)
                .HasForeignKey(d => d.SourceId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("source_check_source_id_d95eb4a7_fk_source_id");
        });

        modelBuilder.Entity<SourceKind>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("source_kind_pkey");

            entity.ToTable("source_kind");

            entity.HasIndex(e => e.AppliedByProposalId, "source_kind_applied_by_proposal_id_c68ab02a");

            entity.HasIndex(e => e.Key, "source_kind_key_a02c799f");

            entity.HasIndex(e => e.Key, "source_kind_key_a02c799f_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "source_kind_key_unique").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "source_kind_verified_by_agent_id_7624bb8f");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.SourceKinds)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("source_kind_applied_by_proposal_id_c68ab02a_fk_proposal_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.SourceKinds)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("source_kind_verified_by_agent_id_7624bb8f_fk_agent_id");
        });

        modelBuilder.Entity<SourceKindLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("source_kind_label_pkey");

            entity.ToTable("source_kind_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "source_kind_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "source_kind_label_vocabulary_id_87c54908");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.SourceKindLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("source_kind_label_vocabulary_id_87c54908_fk_source_kind_id");
        });

        modelBuilder.Entity<StepUpEvent>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("step_up_event_pkey");

            entity.ToTable("step_up_event");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Acrs)
                .HasMaxLength(40)
                .HasColumnName("acrs");
            entity.Property(e => e.AuthTime).HasColumnName("auth_time");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.SessionId).HasColumnName("session_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.Session).WithMany(p => p.StepUpEvents)
                .HasForeignKey(d => d.SessionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("step_up_event_session_id_fkey");

            entity.HasOne(d => d.User).WithMany(p => p.StepUpEvents)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("step_up_event_user_id_fkey");
        });

        modelBuilder.Entity<Tagging>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tagging_pkey");

            entity.ToTable("tagging");

            entity.HasIndex(e => e.TagId, "tagging_tag_id_d0445a7b");

            entity.HasIndex(e => new { e.TagId, e.SubjectType, e.SubjectId }, "tagging_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.SubjectId).HasColumnName("subject_id");
            entity.Property(e => e.SubjectType)
                .HasMaxLength(64)
                .HasColumnName("subject_type");
            entity.Property(e => e.TagId).HasColumnName("tag_id");

            entity.HasOne(d => d.Tag).WithMany(p => p.Taggings)
                .HasForeignKey(d => d.TagId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tagging_tag_id_d0445a7b_fk_tenant_tag_id");
        });

        modelBuilder.Entity<TaxonomyTerm>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("taxonomy_term_pkey");

            entity.ToTable("taxonomy_term");

            entity.HasIndex(e => e.AppliedByProposalId, "taxonomy_term_applied_by_proposal_id_ea0765a9");

            entity.HasIndex(e => e.DimensionId, "taxonomy_term_dimension_id_478bea1a");

            entity.HasIndex(e => new { e.DimensionId, e.Key }, "taxonomy_term_dimension_key_unique").IsUnique();

            entity.HasIndex(e => e.JurisdictionId, "taxonomy_term_jurisdiction_id_key").IsUnique();

            entity.HasIndex(e => e.Key, "taxonomy_term_key_ed6c86d4");

            entity.HasIndex(e => e.Key, "taxonomy_term_key_ed6c86d4_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.ParentId, "taxonomy_term_parent_id_c07ae767");

            entity.HasIndex(e => e.VerifiedByAgentId, "taxonomy_term_verified_by_agent_id_4835349c");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.DimensionId).HasColumnName("dimension_id");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.JurisdictionId).HasColumnName("jurisdiction_id");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.ParentId).HasColumnName("parent_id");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.TaxonomyTerms)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("taxonomy_term_applied_by_proposal_id_ea0765a9_fk_proposal_id");

            entity.HasOne(d => d.Dimension).WithMany(p => p.TaxonomyTerms)
                .HasForeignKey(d => d.DimensionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("taxonomy_term_dimension_id_478bea1a_fk_term_dimension_id");

            entity.HasOne(d => d.Jurisdiction).WithOne(p => p.TaxonomyTerm)
                .HasForeignKey<TaxonomyTerm>(d => d.JurisdictionId)
                .HasConstraintName("taxonomy_term_jurisdiction_id_4069c9bf_fk_jurisdiction_id");

            entity.HasOne(d => d.Parent).WithMany(p => p.InverseParent)
                .HasForeignKey(d => d.ParentId)
                .HasConstraintName("taxonomy_term_parent_id_c07ae767_fk_taxonomy_term_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.TaxonomyTerms)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("taxonomy_term_verified_by_agent_id_4835349c_fk_agent_id");
        });

        modelBuilder.Entity<TaxonomyTermLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("taxonomy_term_label_pkey");

            entity.ToTable("taxonomy_term_label");

            entity.HasIndex(e => e.TermId, "taxonomy_term_label_term_id_17c5cee7");

            entity.HasIndex(e => new { e.TermId, e.Language }, "taxonomy_term_label_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.TermId).HasColumnName("term_id");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");

            entity.HasOne(d => d.Term).WithMany(p => p.TaxonomyTermLabels)
                .HasForeignKey(d => d.TermId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("taxonomy_term_label_term_id_17c5cee7_fk_taxonomy_term_id");
        });

        modelBuilder.Entity<Team>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("team_pkey");

            entity.ToTable("team");

            entity.HasIndex(e => e.Key, "team_key_591f0343");

            entity.HasIndex(e => e.Key, "team_key_591f0343_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "team_key_unique").IsUnique();

            entity.HasIndex(e => e.OrgUnitId, "team_org_unit_id_cece3bb9");

            entity.HasIndex(e => e.Id, "team_tenant_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.Email)
                .HasMaxLength(254)
                .HasColumnName("email");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.OrgUnitId).HasColumnName("org_unit_id");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.OrgUnit).WithMany(p => p.Teams)
                .HasForeignKey(d => d.OrgUnitId)
                .HasConstraintName("team_org_unit_id_cece3bb9_fk_org_unit_id");
        });

        modelBuilder.Entity<TeamLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("team_label_pkey");

            entity.ToTable("team_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "team_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "team_label_vocabulary_id_edd7f386");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.TeamLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("team_label_vocabulary_id_edd7f386_fk_team_id");
        });

        modelBuilder.Entity<TeamMember>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("team_member_pkey");

            entity.ToTable("team_member");

            entity.HasIndex(e => e.TeamId, "team_member_team_id_26812b86");

            entity.HasIndex(e => new { e.TeamId, e.UserId }, "team_member_unique").IsUnique();

            entity.HasIndex(e => e.UserId, "team_member_user_id_9e3ae43b");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.TeamId).HasColumnName("team_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.Team).WithMany(p => p.TeamMembers)
                .HasForeignKey(d => d.TeamId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("team_member_team_id_26812b86_fk_team_id");

            entity.HasOne(d => d.User).WithMany(p => p.TeamMembers)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("team_member_user_id_9e3ae43b_fk_app_user_id");

            entity.HasOne(d => d.UserNavigation).WithMany(p => p.TeamMembers)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("team_member_user_id_same_tenant");
        });

        modelBuilder.Entity<TenantAgent>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_agent_pkey");

            entity.ToTable("tenant_agent");

            entity.HasIndex(e => e.AgentId, "tenant_agent_agent_id_44935829");

            entity.HasIndex(e => e.NextRunAt, "tenant_agent_due_idx").HasFilter("(enabled AND (paused_at IS NULL))");

            entity.HasIndex(e => e.PausedById, "tenant_agent_paused_by_id_74e25639");

            entity.HasIndex(e => e.Id, "tenant_agent_tenant_id_id_unique").IsUnique();

            entity.HasIndex(e => e.AgentId, "tenant_agent_unique").IsUnique();

            entity.HasIndex(e => e.UpdatedById, "tenant_agent_updated_by_id_ef346c74");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AgentId).HasColumnName("agent_id");
            entity.Property(e => e.Cadence)
                .HasMaxLength(16)
                .HasColumnName("cadence");
            entity.Property(e => e.Enabled).HasColumnName("enabled");
            entity.Property(e => e.NextRunAt).HasColumnName("next_run_at");
            entity.Property(e => e.PauseReason).HasColumnName("pause_reason");
            entity.Property(e => e.PausedAt).HasColumnName("paused_at");
            entity.Property(e => e.PausedById).HasColumnName("paused_by_id");
            entity.Property(e => e.RunHour).HasColumnName("run_hour");
            entity.Property(e => e.RunWeekday).HasColumnName("run_weekday");
            entity.Property(e => e.Scope)
                .HasColumnType("jsonb")
                .HasColumnName("scope");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.UpdatedById).HasColumnName("updated_by_id");

            entity.HasOne(d => d.Agent).WithOne(p => p.TenantAgent)
                .HasForeignKey<TenantAgent>(d => d.AgentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_agent_agent_id_44935829_fk_agent_id");

            entity.HasOne(d => d.PausedBy).WithMany(p => p.TenantAgentPausedBies)
                .HasForeignKey(d => d.PausedById)
                .HasConstraintName("tenant_agent_paused_by_id_74e25639_fk_app_user_id");

            entity.HasOne(d => d.UpdatedBy).WithMany(p => p.TenantAgentUpdatedBies)
                .HasForeignKey(d => d.UpdatedById)
                .HasConstraintName("tenant_agent_updated_by_id_ef346c74_fk_app_user_id");
        });

        modelBuilder.Entity<TenantAgentBudget>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_agent_budget_pkey");

            entity.ToTable("tenant_agent_budget");

            entity.HasIndex(e => e.UpdatedById, "tenant_agent_budget_updated_by_id_2b6108b3");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .HasColumnName("currency");
            entity.Property(e => e.MonthlyCap)
                .HasPrecision(10, 2)
                .HasColumnName("monthly_cap");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.UpdatedById).HasColumnName("updated_by_id");

            entity.HasOne(d => d.UpdatedBy).WithMany(p => p.TenantAgentBudgets)
                .HasForeignKey(d => d.UpdatedById)
                .HasConstraintName("tenant_agent_budget_updated_by_id_2b6108b3_fk_app_user_id");
        });

        modelBuilder.Entity<TenantObligation>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_obligation_pkey");

            entity.ToTable("tenant_obligation");

            entity.HasIndex(e => e.ApplicabilityDecidedById, "tenant_obligation_applicability_decided_by_id_851f81c2");

            entity.HasIndex(e => e.ComplianceContactId, "tenant_obligation_compliance_contact_id_9a5c4de7");

            entity.HasIndex(e => e.ComplianceStatusId, "tenant_obligation_compliance_status_id_a03d70bf");

            entity.HasIndex(e => e.FirstLineOwnerId, "tenant_obligation_first_line_owner_id_dc08e92d");

            entity.HasIndex(e => e.ObligationId, "tenant_obligation_obligation_id_238a01f1");

            entity.HasIndex(e => e.OwnerTeamId, "tenant_obligation_owner_team_id_024d4b5c");

            entity.HasIndex(e => e.RiskRatingId, "tenant_obligation_risk_rating_id_e5872e5f");

            entity.HasIndex(e => e.Id, "tenant_obligation_tenant_id_id_unique").IsUnique();

            entity.HasIndex(e => e.ObligationId, "tenant_obligation_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Applicability)
                .HasMaxLength(16)
                .HasColumnName("applicability");
            entity.Property(e => e.ApplicabilityDecidedAt).HasColumnName("applicability_decided_at");
            entity.Property(e => e.ApplicabilityDecidedById).HasColumnName("applicability_decided_by_id");
            entity.Property(e => e.ApplicabilityReason).HasColumnName("applicability_reason");
            entity.Property(e => e.ComplianceContactId).HasColumnName("compliance_contact_id");
            entity.Property(e => e.ComplianceStatusId).HasColumnName("compliance_status_id");
            entity.Property(e => e.EvidenceLocation)
                .HasMaxLength(500)
                .HasColumnName("evidence_location");
            entity.Property(e => e.FirstLineOwnerId).HasColumnName("first_line_owner_id");
            entity.Property(e => e.NextReviewDate).HasColumnName("next_review_date");
            entity.Property(e => e.ObligationId).HasColumnName("obligation_id");
            entity.Property(e => e.OwnerTeamId).HasColumnName("owner_team_id");
            entity.Property(e => e.Process)
                .HasMaxLength(200)
                .HasColumnName("process");
            entity.Property(e => e.RiskRatingId).HasColumnName("risk_rating_id");
            entity.Property(e => e.StatusNote).HasColumnName("status_note");
            entity.Property(e => e.System)
                .HasMaxLength(200)
                .HasColumnName("system");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.ApplicabilityDecidedBy).WithMany(p => p.TenantObligationApplicabilityDecidedBies)
                .HasForeignKey(d => d.ApplicabilityDecidedById)
                .HasConstraintName("tenant_obligation_applicability_decide_851f81c2_fk_app_user_");

            entity.HasOne(d => d.ApplicabilityDecidedByNavigation).WithMany(p => p.TenantObligationApplicabilityDecidedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.ApplicabilityDecidedById)
                .HasConstraintName("tenant_obligation_applicability_decided_by_id_same_tenant");

            entity.HasOne(d => d.ComplianceContact).WithMany(p => p.TenantObligationComplianceContacts)
                .HasForeignKey(d => d.ComplianceContactId)
                .HasConstraintName("tenant_obligation_compliance_contact_id_9a5c4de7_fk_app_user_id");

            entity.HasOne(d => d.ComplianceContactNavigation).WithMany(p => p.TenantObligationComplianceContactNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.ComplianceContactId)
                .HasConstraintName("tenant_obligation_compliance_contact_id_same_tenant");

            entity.HasOne(d => d.ComplianceStatus).WithMany(p => p.TenantObligations)
                .HasForeignKey(d => d.ComplianceStatusId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_obligation_compliance_status_id_a03d70bf_fk_complianc");

            entity.HasOne(d => d.FirstLineOwner).WithMany(p => p.TenantObligationFirstLineOwners)
                .HasForeignKey(d => d.FirstLineOwnerId)
                .HasConstraintName("tenant_obligation_first_line_owner_id_dc08e92d_fk_app_user_id");

            entity.HasOne(d => d.FirstLineOwnerNavigation).WithMany(p => p.TenantObligationFirstLineOwnerNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.FirstLineOwnerId)
                .HasConstraintName("tenant_obligation_first_line_owner_id_same_tenant");

            entity.HasOne(d => d.Obligation).WithOne(p => p.TenantObligation)
                .HasForeignKey<TenantObligation>(d => d.ObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_obligation_obligation_id_238a01f1_fk_obligation_id");

            entity.HasOne(d => d.OwnerTeam).WithMany(p => p.TenantObligations)
                .HasForeignKey(d => d.OwnerTeamId)
                .HasConstraintName("tenant_obligation_owner_team_id_024d4b5c_fk_team_id");

            entity.HasOne(d => d.RiskRating).WithMany(p => p.TenantObligations)
                .HasForeignKey(d => d.RiskRatingId)
                .HasConstraintName("tenant_obligation_risk_rating_id_e5872e5f_fk_risk_rating_id");
        });

        modelBuilder.Entity<TenantObligationScope>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_obligation_scope_pkey");

            entity.ToTable("tenant_obligation_scope");

            entity.HasIndex(e => e.ApplicabilityDecidedById, "tenant_obligation_scope_applicability_decided_by_id_e603c2c1");

            entity.HasIndex(e => e.ComplianceStatusId, "tenant_obligation_scope_compliance_status_id_bb59e6af");

            entity.HasIndex(e => e.OrgUnitId, "tenant_obligation_scope_org_unit_id_92f1b5fd");

            entity.HasIndex(e => e.OwnerId, "tenant_obligation_scope_owner_id_9413597d");

            entity.HasIndex(e => e.OwnerTeamId, "tenant_obligation_scope_owner_team_id_2261c202");

            entity.HasIndex(e => e.ProductId, "tenant_obligation_scope_product_id_913c3510");

            entity.HasIndex(e => e.RiskRatingId, "tenant_obligation_scope_risk_rating_id_4a0cd956");

            entity.HasIndex(e => e.Id, "tenant_obligation_scope_tenant_id_id_unique").IsUnique();

            entity.HasIndex(e => e.TenantObligationId, "tenant_obligation_scope_tenant_obligation_id_685b6776");

            entity.HasIndex(e => new { e.TenantObligationId, e.OrgUnitId, e.ProductId }, "tenant_obligation_scope_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Applicability)
                .HasMaxLength(16)
                .HasColumnName("applicability");
            entity.Property(e => e.ApplicabilityDecidedAt).HasColumnName("applicability_decided_at");
            entity.Property(e => e.ApplicabilityDecidedById).HasColumnName("applicability_decided_by_id");
            entity.Property(e => e.ApplicabilityReason).HasColumnName("applicability_reason");
            entity.Property(e => e.ComplianceStatusId).HasColumnName("compliance_status_id");
            entity.Property(e => e.EvidenceLocation)
                .HasMaxLength(500)
                .HasColumnName("evidence_location");
            entity.Property(e => e.NextReviewDate).HasColumnName("next_review_date");
            entity.Property(e => e.OrgUnitId).HasColumnName("org_unit_id");
            entity.Property(e => e.OwnerId).HasColumnName("owner_id");
            entity.Property(e => e.OwnerTeamId).HasColumnName("owner_team_id");
            entity.Property(e => e.Process)
                .HasMaxLength(200)
                .HasColumnName("process");
            entity.Property(e => e.ProductId).HasColumnName("product_id");
            entity.Property(e => e.RiskRatingId).HasColumnName("risk_rating_id");
            entity.Property(e => e.StatusNote).HasColumnName("status_note");
            entity.Property(e => e.System)
                .HasMaxLength(200)
                .HasColumnName("system");
            entity.Property(e => e.TenantObligationId).HasColumnName("tenant_obligation_id");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.ApplicabilityDecidedBy).WithMany(p => p.TenantObligationScopeApplicabilityDecidedBies)
                .HasForeignKey(d => d.ApplicabilityDecidedById)
                .HasConstraintName("tenant_obligation_sc_applicability_decide_e603c2c1_fk_app_user_");

            entity.HasOne(d => d.ApplicabilityDecidedByNavigation).WithMany(p => p.TenantObligationScopeApplicabilityDecidedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.ApplicabilityDecidedById)
                .HasConstraintName("tenant_obligation_scope_applicability_decided_by_id_same_tenant");

            entity.HasOne(d => d.ComplianceStatus).WithMany(p => p.TenantObligationScopes)
                .HasForeignKey(d => d.ComplianceStatusId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_obligation_sc_compliance_status_id_bb59e6af_fk_complianc");

            entity.HasOne(d => d.OrgUnit).WithMany(p => p.TenantObligationScopes)
                .HasForeignKey(d => d.OrgUnitId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_obligation_scope_org_unit_id_92f1b5fd_fk_org_unit_id");

            entity.HasOne(d => d.Owner).WithMany(p => p.TenantObligationScopeOwners)
                .HasForeignKey(d => d.OwnerId)
                .HasConstraintName("tenant_obligation_scope_owner_id_9413597d_fk_app_user_id");

            entity.HasOne(d => d.OwnerNavigation).WithMany(p => p.TenantObligationScopeOwnerNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.OwnerId)
                .HasConstraintName("tenant_obligation_scope_owner_id_same_tenant");

            entity.HasOne(d => d.OwnerTeam).WithMany(p => p.TenantObligationScopes)
                .HasForeignKey(d => d.OwnerTeamId)
                .HasConstraintName("tenant_obligation_scope_owner_team_id_2261c202_fk_team_id");

            entity.HasOne(d => d.Product).WithMany(p => p.TenantObligationScopes)
                .HasForeignKey(d => d.ProductId)
                .HasConstraintName("tenant_obligation_sc_product_id_913c3510_fk_tenant_pr");

            entity.HasOne(d => d.RiskRating).WithMany(p => p.TenantObligationScopes)
                .HasForeignKey(d => d.RiskRatingId)
                .HasConstraintName("tenant_obligation_sc_risk_rating_id_4a0cd956_fk_risk_rati");

            entity.HasOne(d => d.TenantObligation).WithMany(p => p.TenantObligationScopes)
                .HasForeignKey(d => d.TenantObligationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_obligation_sc_tenant_obligation_id_685b6776_fk_tenant_ob");
        });

        modelBuilder.Entity<TenantProduct>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_product_pkey");

            entity.ToTable("tenant_product");

            entity.HasIndex(e => e.Name, "tenant_product_name_unique").IsUnique();

            entity.HasIndex(e => e.OrgUnitId, "tenant_product_org_unit_id_159c6e80");

            entity.HasIndex(e => e.OwnerUserId, "tenant_product_owner_user_id_cc810b39");

            entity.HasIndex(e => e.Id, "tenant_product_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.LaunchDate).HasColumnName("launch_date");
            entity.Property(e => e.Name)
                .HasMaxLength(200)
                .HasColumnName("name");
            entity.Property(e => e.OrgUnitId).HasColumnName("org_unit_id");
            entity.Property(e => e.OwnerUserId).HasColumnName("owner_user_id");
            entity.Property(e => e.Status)
                .HasMaxLength(8)
                .HasColumnName("status");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.OrgUnit).WithMany(p => p.TenantProducts)
                .HasForeignKey(d => d.OrgUnitId)
                .HasConstraintName("tenant_product_org_unit_id_159c6e80_fk_org_unit_id");

            entity.HasOne(d => d.OwnerUser).WithMany(p => p.TenantProducts)
                .HasForeignKey(d => d.OwnerUserId)
                .HasConstraintName("tenant_product_owner_user_id_cc810b39_fk_app_user_id");

            entity.HasOne(d => d.OwnerUserNavigation).WithMany(p => p.TenantProducts)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.OwnerUserId)
                .HasConstraintName("tenant_product_owner_user_id_same_tenant");
        });

        modelBuilder.Entity<TenantProductTerm>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_product_term_pkey");

            entity.ToTable("tenant_product_term");

            entity.HasIndex(e => e.ProductId, "tenant_product_term_product_id_5d378aeb");

            entity.HasIndex(e => e.TermId, "tenant_product_term_term_id_9aed82ee");

            entity.HasIndex(e => new { e.ProductId, e.TermId }, "tenant_product_term_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.ProductId).HasColumnName("product_id");
            entity.Property(e => e.TermId).HasColumnName("term_id");

            entity.HasOne(d => d.Product).WithMany(p => p.TenantProductTerms)
                .HasForeignKey(d => d.ProductId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_product_term_product_id_5d378aeb_fk_tenant_product_id");

            entity.HasOne(d => d.Term).WithMany(p => p.TenantProductTerms)
                .HasForeignKey(d => d.TermId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_product_term_term_id_9aed82ee_fk_taxonomy_term_id");
        });

        modelBuilder.Entity<TenantReach>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_reach_pkey");

            entity.ToTable("tenant_reach");

            entity.HasIndex(e => e.ChangedById, "tenant_reach_changed_by_id_af616704");

            entity.HasIndex(e => e.RequestId, "tenant_reach_request_id_9c34353d");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.ChangedAt).HasColumnName("changed_at");
            entity.Property(e => e.ChangedById).HasColumnName("changed_by_id");
            entity.Property(e => e.Enabled).HasColumnName("enabled");
            entity.Property(e => e.RequestId).HasColumnName("request_id");

            entity.HasOne(d => d.ChangedBy).WithMany(p => p.TenantReaches)
                .HasForeignKey(d => d.ChangedById)
                .HasConstraintName("tenant_reach_changed_by_id_af616704_fk_app_user_id");

            entity.HasOne(d => d.ChangedByNavigation).WithMany(p => p.TenantReaches)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.ChangedById)
                .HasConstraintName("tenant_reach_changed_by_id_same_tenant");

            entity.HasOne(d => d.Request).WithMany(p => p.TenantReaches)
                .HasForeignKey(d => d.RequestId)
                .HasConstraintName("tenant_reach_request_id_9c34353d_fk_tenant_reach_request_id");
        });

        modelBuilder.Entity<TenantReachRequest>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_reach_request_pkey");

            entity.ToTable("tenant_reach_request");

            entity.HasIndex(e => e.DecidedById, "tenant_reach_request_decided_by_id_81bf4f55");

            entity.HasIndex(e => e.RequestedById, "tenant_reach_request_requested_by_id_31bcde93");

            entity.HasIndex(e => e.Id, "tenant_reach_request_tenant_id_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.DecidedAt).HasColumnName("decided_at");
            entity.Property(e => e.DecidedById).HasColumnName("decided_by_id");
            entity.Property(e => e.RequestedAt).HasColumnName("requested_at");
            entity.Property(e => e.RequestedById).HasColumnName("requested_by_id");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.DecidedBy).WithMany(p => p.TenantReachRequestDecidedBies)
                .HasForeignKey(d => d.DecidedById)
                .HasConstraintName("tenant_reach_request_decided_by_id_81bf4f55_fk_app_user_id");

            entity.HasOne(d => d.DecidedByNavigation).WithMany(p => p.TenantReachRequestDecidedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.DecidedById)
                .HasConstraintName("tenant_reach_request_decided_by_id_same_tenant");

            entity.HasOne(d => d.RequestedBy).WithMany(p => p.TenantReachRequestRequestedBies)
                .HasForeignKey(d => d.RequestedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_reach_request_requested_by_id_31bcde93_fk_app_user_id");

            entity.HasOne(d => d.RequestedByNavigation).WithMany(p => p.TenantReachRequestRequestedByNavigations)
                .HasPrincipalKey(p => p.UserId)
                .HasForeignKey(d => d.RequestedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_reach_request_requested_by_id_same_tenant");
        });

        modelBuilder.Entity<TenantRole>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_role_pkey");

            entity.ToTable("tenant_role");

            entity.HasIndex(e => e.EntraAppRole, "tenant_role_entra_app_role_unique").IsUnique();

            entity.HasIndex(e => e.Key, "tenant_role_key_4ba6bd80");

            entity.HasIndex(e => e.Key, "tenant_role_key_4ba6bd80_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "tenant_role_key_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.EntraAppRole)
                .HasMaxLength(120)
                .HasColumnName("entra_app_role");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.Permissions)
                .HasColumnType("character varying(64)[]")
                .HasColumnName("permissions");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
        });

        modelBuilder.Entity<TenantRoleLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_role_label_pkey");

            entity.ToTable("tenant_role_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "tenant_role_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "tenant_role_label_vocabulary_id_5e4f6849");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.TenantRoleLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_role_label_vocabulary_id_5e4f6849_fk_tenant_role_id");
        });

        modelBuilder.Entity<TenantTag>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_tag_pkey");

            entity.ToTable("tenant_tag");

            entity.HasIndex(e => e.Key, "tenant_tag_key_7d52fe12");

            entity.HasIndex(e => e.Key, "tenant_tag_key_7d52fe12_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "tenant_tag_key_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<TenantTagLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("tenant_tag_label_pkey");

            entity.ToTable("tenant_tag_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "tenant_tag_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "tenant_tag_label_vocabulary_id_0298648b");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.TenantTagLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("tenant_tag_label_vocabulary_id_0298648b_fk_tenant_tag_id");
        });

        modelBuilder.Entity<TermDimension>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("term_dimension_pkey");

            entity.ToTable("term_dimension");

            entity.HasIndex(e => e.AppliedByProposalId, "term_dimension_applied_by_proposal_id_ae183b95");

            entity.HasIndex(e => e.Key, "term_dimension_key_0bb2460a");

            entity.HasIndex(e => e.Key, "term_dimension_key_0bb2460a_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "term_dimension_key_unique").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "term_dimension_verified_by_agent_id_c4c3cb9e");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.RestrictsFootprint).HasColumnName("restricts_footprint");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.TermDimensions)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("term_dimension_applied_by_proposal_id_ae183b95_fk_proposal_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.TermDimensions)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("term_dimension_verified_by_agent_id_c4c3cb9e_fk_agent_id");
        });

        modelBuilder.Entity<TermDimensionLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("term_dimension_label_pkey");

            entity.ToTable("term_dimension_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "term_dimension_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "term_dimension_label_vocabulary_id_d3dd1e80");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.TermDimensionLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("term_dimension_label_vocabulary_id_d3dd1e80_fk_term_dime");
        });

        modelBuilder.Entity<Urgency>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("urgency_pkey");

            entity.ToTable("urgency");

            entity.HasIndex(e => e.AppliedByProposalId, "urgency_applied_by_proposal_id_34f884a5");

            entity.HasIndex(e => e.Key, "urgency_key_0d8c5b69");

            entity.HasIndex(e => e.Key, "urgency_key_0d8c5b69_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.Key, "urgency_key_unique").IsUnique();

            entity.HasIndex(e => e.VerifiedByAgentId, "urgency_verified_by_agent_id_2ed436ff");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Active).HasColumnName("active");
            entity.Property(e => e.AppliedByProposalId).HasColumnName("applied_by_proposal_id");
            entity.Property(e => e.Created).HasColumnName("created");
            entity.Property(e => e.IsDefault).HasColumnName("is_default");
            entity.Property(e => e.IsSystem).HasColumnName("is_system");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Kind)
                .HasMaxLength(40)
                .HasColumnName("kind");
            entity.Property(e => e.Ordinal).HasColumnName("ordinal");
            entity.Property(e => e.SlaDays).HasColumnName("sla_days");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");
            entity.Property(e => e.VerifiedByAgentId).HasColumnName("verified_by_agent_id");
            entity.Property(e => e.VerifiedOrigin)
                .HasMaxLength(16)
                .HasColumnName("verified_origin");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.AppliedByProposal).WithMany(p => p.Urgencies)
                .HasForeignKey(d => d.AppliedByProposalId)
                .HasConstraintName("urgency_applied_by_proposal_id_34f884a5_fk_proposal_id");

            entity.HasOne(d => d.VerifiedByAgent).WithMany(p => p.Urgencies)
                .HasForeignKey(d => d.VerifiedByAgentId)
                .HasConstraintName("urgency_verified_by_agent_id_2ed436ff_fk_agent_id");
        });

        modelBuilder.Entity<UrgencyLabel>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("urgency_label_pkey");

            entity.ToTable("urgency_label");

            entity.HasIndex(e => new { e.VocabularyId, e.Language }, "urgency_label_unique").IsUnique();

            entity.HasIndex(e => e.VocabularyId, "urgency_label_vocabulary_id_17762b38");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.IsMachine).HasColumnName("is_machine");
            entity.Property(e => e.IsOriginal).HasColumnName("is_original");
            entity.Property(e => e.Language)
                .HasMaxLength(8)
                .HasColumnName("language");
            entity.Property(e => e.Text)
                .HasMaxLength(200)
                .HasColumnName("text");
            entity.Property(e => e.VocabularyId).HasColumnName("vocabulary_id");

            entity.HasOne(d => d.Vocabulary).WithMany(p => p.UrgencyLabels)
                .HasForeignKey(d => d.VocabularyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("urgency_label_vocabulary_id_17762b38_fk_urgency_id");
        });

        modelBuilder.Entity<UserSession>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("user_session_pkey");

            entity.ToTable("user_session");

            entity.HasIndex(e => e.UserId, "user_session_user_idx").HasFilter("(revoked_at IS NULL)");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            entity.Property(e => e.Ip).HasColumnName("ip");
            entity.Property(e => e.LastSeenAt).HasColumnName("last_seen_at");
            entity.Property(e => e.RevokedAt).HasColumnName("revoked_at");
            entity.Property(e => e.RevokedReason)
                .HasMaxLength(64)
                .HasDefaultValueSql("''::character varying")
                .HasColumnName("revoked_reason");
            entity.Property(e => e.Ticket).HasColumnName("ticket");
            entity.Property(e => e.UserAgent)
                .HasMaxLength(400)
                .HasDefaultValueSql("''::character varying")
                .HasColumnName("user_agent");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.HasOne(d => d.User).WithMany(p => p.UserSessions)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("user_session_user_id_fkey");
        });

        modelBuilder.Entity<Verification>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("verification_pkey");

            entity.ToTable("verification");

            entity.HasIndex(e => new { e.SubjectType, e.SubjectId, e.VerifiedAt }, "verification_subject_idx").IsDescending(false, false, true);

            entity.HasIndex(e => e.VerifiedById, "verification_verified_by_id_9f93e1ce");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Note).HasColumnName("note");
            entity.Property(e => e.Outcome)
                .HasMaxLength(32)
                .HasColumnName("outcome");
            entity.Property(e => e.SubjectId).HasColumnName("subject_id");
            entity.Property(e => e.SubjectType)
                .HasMaxLength(32)
                .HasColumnName("subject_type");
            entity.Property(e => e.VerifiedAt).HasColumnName("verified_at");
            entity.Property(e => e.VerifiedById).HasColumnName("verified_by_id");

            entity.HasOne(d => d.VerifiedBy).WithMany(p => p.Verifications)
                .HasForeignKey(d => d.VerifiedById)
                .HasConstraintName("verification_verified_by_id_9f93e1ce_fk_app_user_id");
        });

        modelBuilder.Entity<VocabularySuggestion>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("vocabulary_suggestion_pkey");

            entity.ToTable("vocabulary_suggestion");

            entity.HasIndex(e => e.Key, "vocabulary_suggestion_key_aa8d67f8");

            entity.HasIndex(e => e.Key, "vocabulary_suggestion_key_aa8d67f8_like").HasOperators(new[] { "varchar_pattern_ops" });

            entity.HasIndex(e => e.SuggestedById, "vocabulary_suggestion_suggested_by_id_b0fee2d6");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.Key)
                .HasMaxLength(80)
                .HasColumnName("key");
            entity.Property(e => e.Labels)
                .HasColumnType("jsonb")
                .HasColumnName("labels");
            entity.Property(e => e.ListName)
                .HasMaxLength(40)
                .HasColumnName("list_name");
            entity.Property(e => e.ResolvedAt).HasColumnName("resolved_at");
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .HasColumnName("status");
            entity.Property(e => e.SuggestedById).HasColumnName("suggested_by_id");
            entity.Property(e => e.UsageNote).HasColumnName("usage_note");

            entity.HasOne(d => d.SuggestedBy).WithMany(p => p.VocabularySuggestions)
                .HasForeignKey(d => d.SuggestedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("vocabulary_suggestion_suggested_by_id_b0fee2d6_fk_app_user_id");
        });

        modelBuilder.Entity<WatchedMarket>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("watched_market_pkey");

            entity.ToTable("watched_market");

            entity.HasIndex(e => e.AddedById, "watched_market_added_by_id_de1b85b0");

            entity.HasIndex(e => e.JurisdictionId, "watched_market_jurisdiction_id_490820fb");

            entity.HasIndex(e => e.JurisdictionId, "watched_market_unique").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AddedAt).HasColumnName("added_at");
            entity.Property(e => e.AddedById).HasColumnName("added_by_id");
            entity.Property(e => e.JurisdictionId).HasColumnName("jurisdiction_id");

            entity.HasOne(d => d.AddedBy).WithMany(p => p.WatchedMarkets)
                .HasForeignKey(d => d.AddedById)
                .HasConstraintName("watched_market_added_by_id_de1b85b0_fk_app_user_id");

            entity.HasOne(d => d.Jurisdiction).WithOne(p => p.WatchedMarket)
                .HasForeignKey<WatchedMarket>(d => d.JurisdictionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("watched_market_jurisdiction_id_490820fb_fk_jurisdiction_id");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
