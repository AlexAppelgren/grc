namespace ComplianceWatch.Platform.Auth;

/// <summary>
/// Permissions are code, roles are rows (ID-09). The constants are the PRD section 6 matrix
/// as the SEB edition amends it (docs/seb/SPEC.md section 5): the multi-bank permissions
/// (tenants.manage, support_access.grant, tokens.create) are gone, and feedback.create and
/// feedback.manage are new. A screen or a route asks for a permission, never a role.
/// </summary>
public static class Permissions
{
    public const string LibraryRead = "library.read";
    public const string WatchRead = "watch.read";
    public const string RoadmapRead = "roadmap.read";
    public const string SearchUse = "search.use";
    public const string CommentsWrite = "comments.write";
    public const string ProblemsReport = "problems.report";
    public const string RegisterRead = "register.read";
    public const string CasesRead = "cases.read";
    public const string ReportsRead = "reports.read";
    public const string AuditRead = "audit.read";
    public const string FootprintRequest = "footprint.request";
    public const string FootprintApprove = "footprint.approve";
    public const string CasesTriage = "cases.triage";
    public const string CasesWork = "cases.work";
    public const string CasesContribute = "cases.contribute";
    public const string CasesSignoff = "cases.signoff";
    public const string RegisterEdit = "register.edit";
    public const string GapsEdit = "gaps.edit";
    public const string ApplicabilityApprove = "applicability.approve";
    public const string RiskAcceptApprove = "risk.accept.approve";
    public const string ProposalsCreate = "proposals.create";
    public const string PrivateRecordsApprove = "private_records.approve";
    public const string ExportsCreate = "exports.create";
    public const string AiLogRead = "ai_log.read";
    public const string MembersManage = "members.manage";
    public const string RolesManage = "roles.manage";
    public const string SecurityManage = "security.manage";
    public const string VocabManage = "vocab.manage";
    public const string WorkflowManage = "workflow.manage";
    public const string AgentsManage = "agents.manage";
    public const string IntegrationsManage = "integrations.manage";
    public const string AgentAccessManage = "agent_access.manage";
    public const string FeedbackCreate = "feedback.create";
    public const string FeedbackManage = "feedback.manage";

    // The library team's permissions (the platform roles library_editor and platform_admin).
    public const string ProposalsReview = "proposals.review";
    public const string LibraryVocabManage = "library_vocab.manage";
    public const string SourcesManage = "sources.manage";
    public const string EvalManage = "eval.manage";
    public const string AgentDefinitionsManage = "agent_definitions.manage";
    public const string SystemHealth = "system.health";

    /// <summary>Four eyes applies to every approve permission: never the requester. Not to applicability.approve (D-75).</summary>
    public static readonly IReadOnlySet<string> Approve = new HashSet<string>
    {
        FootprintApprove, CasesSignoff, RiskAcceptApprove, ProposalsReview, PrivateRecordsApprove,
    };

    /// <summary>The scopes a machine principal may hold (ID-10, ACC-03 as amended by ADR 0074).</summary>
    public static class Scopes
    {
        public const string AgentRunsWrite = "agent-runs:write";
        public const string SourcesWrite = "sources:write";
        public const string ChangesWrite = "changes:write";
        public const string ProposalsWrite = "proposals:write";
        public const string ProposalsReview = "proposals:review";
        public const string LibraryRead = "library:read";
        public const string SearchRead = "search:read";
        public const string TenantRead = "tenant:read";
        public const string UpcomingRead = "upcoming:read";

        /// <summary>What an agent access entry may hold: reads only (ACC-03). A check constraint on machine_principal holds the same set.</summary>
        public static readonly IReadOnlySet<string> AgentAccess = new HashSet<string> { LibraryRead, SearchRead, UpcomingRead, TenantRead };
    }
}
