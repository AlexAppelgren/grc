using System.Text;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Reports;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Cases;

/// <summary>
/// The case file as an export (CAS-07): the same text `GET /changes/{changeId}/case-file`
/// answers, as plain UTF-8, in the language of the person who asked for it. `subjectId` names
/// the case. The check runs when the export is asked for and on every download: the person
/// must be able to read cases, and the case must exist (404 otherwise).
/// </summary>
public sealed class CaseFileExporter(AppDb db, CaseFile file) : IExporter
{
    public string Kind => "case_file";
    public IReadOnlySet<string> Formats { get; } = new HashSet<string> { "txt" };

    public async Task Check(Caller caller, Guid? subjectId, CancellationToken ct)
    {
        if (!caller.Has(Permissions.CasesRead))
            throw new ProblemException(403, "permission_denied", "You do not have access to this.") { RequiredPermission = Permissions.CasesRead };
        if (subjectId is null || !await db.ChangeCases.AnyAsync(c => c.Id == subjectId, ct)) throw Problems.NotFound();
    }

    public async Task<byte[]> Build(ExportJob job, CancellationToken ct)
    {
        var changeId = await db.ChangeCases.Where(c => c.Id == job.SubjectId).Select(c => (Guid?)c.ChangeId).FirstOrDefaultAsync(ct)
            ?? throw Problems.Of("validation_error", "The case this export names does not exist.");
        return Encoding.UTF8.GetBytes(await file.Write(changeId, ct, job.RequestedById));
    }
}
